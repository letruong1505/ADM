using AssetManager.Api.Auth;
using AssetManager.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Licensing;

public static class LicenseEndpoints
{
    public static readonly string Version =
        typeof(LicenseEndpoints).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public static void MapLicenseEndpoints(this WebApplication app)
    {
        app.MapGet("/api/license", async (LicenseService lic) => Results.Ok(await lic.GetStatusAsync()))
            .RequireAuthorization(Policies.PasswordChangeAllowed);

        app.MapPost("/api/license/activate", async (ActivateLicenseRequest req, LicenseService lic) =>
        {
            try { return Results.Ok(await lic.ActivateAsync(req.Key)); }
            catch (LicenseException ex) { return Responses.Error(422, ex.Message); }
        }).RequireAuthorization(Policies.Admin);

        // Kích hoạt từ xa: hỏi Worker xem máy chủ này đã được cấp mã chưa.
        app.MapPost("/api/license/claim", async (LicenseService lic, IHttpClientFactory http) =>
        {
            try
            {
                var got = await lic.ClaimAsync(http.CreateClient("license"));
                var status = await lic.GetStatusAsync();
                return Results.Ok(new { received = got, status });
            }
            catch (LicenseException ex) { return Responses.Error(422, ex.Message); }
            catch (HttpRequestException) { return Responses.Error(503, "Không kết nối được máy chủ bản quyền. Kiểm tra internet rồi thử lại."); }
            catch (TaskCanceledException) { return Responses.Error(503, "Máy chủ bản quyền phản hồi quá chậm. Thử lại sau."); }
        }).RequireAuthorization(Policies.Admin);
    }

    /// <summary>Số chi nhánh tối đa theo gói đã kích hoạt; null là không giới hạn.</summary>
    public static async Task<string?> CheckBranchLimitAsync(LicenseService lic, AppDbContext db)
    {
        var status = await lic.GetStatusAsync();
        if (status.BranchLimit is not { } limit || limit <= 0) return null;
        var count = await db.Branches.CountAsync();
        return count >= limit
            ? $"Gói bản quyền hiện tại cho tối đa {limit} chi nhánh. Nâng gói để thêm chi nhánh; dữ liệu hiện có không bị ảnh hưởng."
            : null;
    }
}

/// <summary>Khi chưa kích hoạt quá hạn dùng thử, hết hạn hoặc bị thu hồi: chỉ cho xem, chặn mọi thao tác ghi.</summary>
public sealed class LicenseWriteGuardMiddleware(RequestDelegate next)
{
    private static readonly string[] AlwaysAllowed = { "/api/auth", "/api/license", "/api/setup" };

    public async Task InvokeAsync(HttpContext ctx, LicenseService lic)
    {
        var method = ctx.Request.Method;
        var path = ctx.Request.Path.Value ?? string.Empty;
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method)
            && path.StartsWith("/api", StringComparison.OrdinalIgnoreCase)
            && !AlwaysAllowed.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            var status = await lic.GetStatusAsync();
            if (!status.CanWrite)
            {
                ctx.Response.StatusCode = StatusCodes.Status402PaymentRequired;
                await ctx.Response.WriteAsJsonAsync(new { error = (status.Note ?? "Bản quyền không còn hiệu lực.") + " Vào mục Bản quyền để kích hoạt." });
                return;
            }
        }
        await next(ctx);
    }
}

/// <summary>Mỗi 2 giờ: nhận mã mới từ Worker (kích hoạt, gia hạn từ xa) và kiểm tra thu hồi.</summary>
public sealed class LicenseBackgroundService(IServiceScopeFactory scopes, IHttpClientFactory http, ILogger<LicenseBackgroundService> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var lic = scope.ServiceProvider.GetRequiredService<LicenseService>();
                var client = http.CreateClient("license");
                if (await lic.ClaimAsync(client, stoppingToken))
                    log.LogInformation("Đã nhận mã kích hoạt mới từ máy chủ bản quyền.");
                await lic.CheckRevocationAsync(client, LicenseEndpoints.Version, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Mất mạng hay máy chủ bản quyền lỗi: giữ nguyên trạng thái, thử lại lần sau.
                log.LogWarning("Kiểm tra bản quyền chưa được: {Message}", ex.Message);
            }

            try { await Task.Delay(TimeSpan.FromHours(2), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}

public sealed record ActivateLicenseRequest(string Key);
