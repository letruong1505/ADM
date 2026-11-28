using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace AssetManager.Api.Tests;

public sealed class CustodyAndNotificationTests
{
    private const string AdminPassword = "Admin#2026Strong";
    private const string TempPassword = "Temp#2026Strong";
    private const string NewPassword = "Ketoan#2026Strong";

    [Fact]
    public async Task Recovery_Notifies_Other_Accountants_And_Custody_Changes_Are_Recorded()
    {
        using var factory = new ApiFactory();
        await factory.EnsureDatabaseAsync();
        var client = factory.CreateClient();

        // Thiết lập: kế toán đầu tiên và một kế toán thứ hai cùng chi nhánh.
        var setup = await Send(client, HttpMethod.Post, "/api/setup", null, new
        {
            fullName = "Kế toán 1", username = "admin", email = "admin@example.vn", password = AdminPassword
        });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var recoveryKey = (await ReadAsync(setup)).GetProperty("recoveryKey").GetString()!;

        var admin = await LoginAsync(client, "admin", AdminPassword);
        var hn = await CreateBranchAsync(client, admin.Token, "HN", "Hà Nội");
        await CreateUserAsync(client, admin.Token, "ketoan2", "Accountant", hn);

        // Khôi phục kế toán đầu tiên bằng mã khôi phục.
        var recovered = await Send(client, HttpMethod.Post, "/api/auth/recover-admin", null, new
        {
            username = "admin", recoveryKey, newPassword = NewPassword
        });
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);

        // Kế toán thứ hai nhận thông báo; người khôi phục thì không.
        var other = await LoginAsync(client, "ketoan2", TempPassword);
        var notes = await ReadAsync(await Send(client, HttpMethod.Get, "/api/notifications", other.Token));
        Assert.Equal(1, notes.GetArrayLength());
        Assert.Contains("admin", notes[0].GetProperty("message").GetString()!);
        Assert.Equal(JsonValueKind.Null, notes[0].GetProperty("readAtUtc").ValueKind);

        var noteId = notes[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent,
            (await Send(client, HttpMethod.Post, $"/api/notifications/{noteId}/read", other.Token)).StatusCode);

        var adminAfter = await LoginAsync(client, "admin", NewPassword);
        Assert.Equal(0, (await ReadAsync(await Send(client, HttpMethod.Get, "/api/notifications", adminAfter.Token))).GetArrayLength());

        // Đổi người quản lý: ghi lịch sử, không đổi chi nhánh, không cho để trống người quản lý.
        var assetId = await CreateAssetAsync(client, adminAfter.Token, "HN-TSCD-000001", "Máy lạnh", hn);
        var manager = Guid.NewGuid();
        var change = await Send(client, HttpMethod.Post, $"/api/assets/{assetId}/custodian", adminAfter.Token, new
        {
            departmentId = (Guid?)null, managerId = manager, effectiveDate = "2026-11-01", reason = "Bàn giao", documentRef = "QD-1"
        });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        var history = await ReadAsync(await Send(client, HttpMethod.Get, $"/api/assets/{assetId}/custody-history", adminAfter.Token));
        Assert.Equal(1, history.GetArrayLength());
        Assert.Equal(manager, history[0].GetProperty("toManagerId").GetGuid());

        var noOp = await Send(client, HttpMethod.Post, $"/api/assets/{assetId}/custodian", adminAfter.Token, new
        {
            departmentId = (Guid?)null, managerId = manager, effectiveDate = "2026-11-02", reason = "Lặp lại", documentRef = (string?)null
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noOp.StatusCode);

        var empty = await Send(client, HttpMethod.Post, $"/api/assets/{assetId}/custodian", adminAfter.Token, new
        {
            departmentId = (Guid?)null, managerId = Guid.Empty, effectiveDate = "2026-11-03", reason = "Nghỉ việc", documentRef = (string?)null
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
    }

    private static async Task<Guid> CreateBranchAsync(HttpClient client, string token, string code, string name)
    {
        var r = await Send(client, HttpMethod.Post, "/api/admin/branches", token, new { code, name });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await ReadAsync(r)).GetProperty("id").GetGuid();
    }

    private static async Task CreateUserAsync(HttpClient client, string token, string username, string role, Guid branchId)
    {
        var r = await Send(client, HttpMethod.Post, "/api/admin/users", token, new
        {
            fullName = username, username, email = $"{username}@example.vn", role, allBranches = false,
            branchIds = new[] { branchId }, temporaryPassword = TempPassword
        });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    private static async Task<Guid> CreateAssetAsync(HttpClient client, string token, string code, string name, Guid branchId)
    {
        var r = await Send(client, HttpMethod.Post, "/api/assets", token, new
        {
            code, name, ownerBranchId = branchId, cost = 12_000_000, usefulLifeMonths = 60, depreciationStart = "2026-01-01"
        });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await ReadAsync(r)).GetProperty("id").GetGuid();
    }

    private static async Task<(string Token, bool MustChange)> LoginAsync(HttpClient client, string username, string password)
    {
        var r = await Send(client, HttpMethod.Post, "/api/auth/login", null, new { username, password });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await ReadAsync(r);
        return (body.GetProperty("token").GetString()!, body.GetProperty("mustChangePassword").GetBoolean());
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
