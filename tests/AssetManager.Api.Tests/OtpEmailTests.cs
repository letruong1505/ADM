using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AssetManager.Api.Email;
using AssetManager.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AssetManager.Api.Tests;

/// <summary>Quên mật khẩu: kế toán trưởng thêm email, cài hộp thư gửi mã; người dùng nhận mã OTP 6 số để đặt lại mật khẩu.</summary>
public sealed class OtpEmailTests
{
    private const string AdminPassword = "Ketoan#2026Strong";
    private const string StaffTemp = "Temp#2026Strong!";
    private const string StaffNew = "Moi#2026Strong!x";

    private sealed class FakeSender : IEmailSender
    {
        public List<(string To, string Body, string Password)> Sent { get; } = new();
        public bool Fail { get; set; }

        public Task SendAsync(EmailSettings settings, string to, string subject, string body, CancellationToken ct = default)
        {
            if (Fail) throw new InvalidOperationException("Sai mật khẩu ứng dụng");
            Sent.Add((to, body, settings.Password));
            return Task.CompletedTask;
        }

        public string LastCode() => Regex.Match(Sent[^1].Body, @"\b(\d{6})\b").Groups[1].Value;
    }

    [Fact]
    public async Task Staff_Reset_Password_With_Email_Otp()
    {
        var mail = new FakeSender();
        using var factory = new ApiFactory(services: s => { s.RemoveAll<IEmailSender>(); s.AddSingleton<IEmailSender>(mail); });
        await factory.EnsureDatabaseAsync();
        using (var scope = factory.Services.CreateScope())
            Assert.True(await DatabaseSetup.SeedDefaultAdminAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>()));
        var client = factory.CreateClient();

        var first = await Login(client, "admin", "Admin");
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/auth/change-password", first, new { currentPassword = "Admin", newPassword = AdminPassword })).StatusCode);
        var admin = await Login(client, "admin", AdminPassword);

        // Chưa cài email gửi mã: báo rõ phải nhờ kế toán trưởng cài.
        Assert.Equal((HttpStatusCode)503, (await Send(client, HttpMethod.Post, "/api/auth/otp/request", null, new { username = "admin" })).StatusCode);

        // Kế toán trưởng cài hộp thư gửi mã; mật khẩu ứng dụng không bao giờ trả về phần mềm.
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Put, "/api/admin/settings/email", admin, new
        {
            host = "smtp.gmail.com", port = 587, security = "starttls", username = "guima@congty.vn", password = "app-pass-123", fromAddress = "guima@congty.vn", fromName = "Quản lý tài sản"
        })).StatusCode);
        var settings = await Read(await Send(client, HttpMethod.Get, "/api/admin/settings/email", admin));
        Assert.True(settings.GetProperty("hasPassword").GetBoolean());
        Assert.False(settings.TryGetProperty("password", out _));
        Assert.DoesNotContain("app-pass-123", settings.GetRawText());
        // Lưu lại không gửi mật khẩu thì giữ mật khẩu cũ.
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Put, "/api/admin/settings/email", admin, new
        {
            host = "smtp.gmail.com", port = 587, security = "starttls", username = "guima@congty.vn", password = (string?)null, fromAddress = "guima@congty.vn"
        })).StatusCode);

        // Kế toán trưởng thêm email cho chính mình và gửi thử.
        var me = await Read(await Send(client, HttpMethod.Get, "/api/auth/me", admin));
        var adminId = me.GetProperty("id").GetGuid();
        Assert.Equal((HttpStatusCode)422, (await Send(client, HttpMethod.Put, $"/api/admin/users/{adminId}/email", admin, new { email = "khong-phai-email" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Put, $"/api/admin/users/{adminId}/email", admin, new { email = "ketoantruong@congty.vn" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/admin/settings/email/test", admin, new { to = (string?)null })).StatusCode);
        Assert.Equal("ketoantruong@congty.vn", mail.Sent[^1].To);
        Assert.Equal("app-pass-123", mail.Sent[^1].Password);

        // Tạo kế toán có email; một tài khoản khác chưa có email.
        var staff = await Send(client, HttpMethod.Post, "/api/admin/users", admin, new
        {
            fullName = "Lê Thị Hoa", username = "kt.hoa", email = "hoa@congty.vn", role = "Accountant", allBranches = true,
            branchIds = Array.Empty<Guid>(), provinceIds = Array.Empty<Guid>(), temporaryPassword = StaffTemp
        });
        Assert.True(staff.IsSuccessStatusCode, await staff.Content.ReadAsStringAsync());
        var noMail = await Send(client, HttpMethod.Post, "/api/admin/users", admin, new
        {
            fullName = "Trần Văn Nam", username = "kt.nam", email = "", role = "Director", allBranches = true,
            branchIds = Array.Empty<Guid>(), provinceIds = Array.Empty<Guid>(), temporaryPassword = StaffTemp
        });
        Assert.True(noMail.IsSuccessStatusCode, await noMail.Content.ReadAsStringAsync());

        // Tài khoản không có email và tên không tồn tại: cùng một thông báo, không gửi thư.
        var sentBefore = mail.Sent.Count;
        var r1 = await Send(client, HttpMethod.Post, "/api/auth/otp/request", null, new { username = "kt.nam" });
        var r2 = await Send(client, HttpMethod.Post, "/api/auth/otp/request", null, new { username = "khongco" });
        Assert.Equal((HttpStatusCode)422, r1.StatusCode);
        Assert.Equal(await r1.Content.ReadAsStringAsync(), await r2.Content.ReadAsStringAsync());
        Assert.Equal(sentBefore, mail.Sent.Count);

        // Gửi mã: chỉ báo email đã che bớt.
        var sent = await Read(await Send(client, HttpMethod.Post, "/api/auth/otp/request", null, new { username = "KT.Hoa" }));
        Assert.Equal("h***a@congty.vn", sent.GetProperty("sentTo").GetString());
        Assert.Equal("hoa@congty.vn", mail.Sent[^1].To);
        var code = mail.LastCode();
        Assert.Matches(@"^\d{6}$", code);
        // Gửi lại ngay bị chặn 60 giây.
        Assert.Equal((HttpStatusCode)429, (await Send(client, HttpMethod.Post, "/api/auth/otp/request", null, new { username = "kt.hoa" })).StatusCode);

        // Mật khẩu yếu bị từ chối trước khi tính lần sai; sai mã thì báo số lần còn lại.
        Assert.Equal((HttpStatusCode)422, (await Send(client, HttpMethod.Post, "/api/auth/otp/reset", null, new { username = "kt.hoa", code, newPassword = "yeu" })).StatusCode);
        var wrong = code == "000000" ? "111111" : "000000";
        var bad = await Send(client, HttpMethod.Post, "/api/auth/otp/reset", null, new { username = "kt.hoa", code = wrong, newPassword = StaffNew });
        Assert.Equal((HttpStatusCode)422, bad.StatusCode);
        Assert.Contains("Còn 4 lần", await bad.Content.ReadAsStringAsync());

        // Đúng mã: đặt mật khẩu mới, không bị buộc đổi nữa, mật khẩu tạm hết hiệu lực, mã chỉ dùng một lần.
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/auth/otp/reset", null, new { username = "kt.hoa", code = $"{code[..3]} {code[3..]}", newPassword = StaffNew })).StatusCode);
        var login = await Send(client, HttpMethod.Post, "/api/auth/login", null, new { username = "kt.hoa", password = StaffNew });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.False((await Read(login)).GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(client, HttpMethod.Post, "/api/auth/login", null, new { username = "kt.hoa", password = StaffTemp })).StatusCode);
        Assert.Equal((HttpStatusCode)422, (await Send(client, HttpMethod.Post, "/api/auth/otp/reset", null, new { username = "kt.hoa", code, newPassword = "Khac#2026Strong!x" })).StatusCode);

        // Kế toán trưởng nhận thông báo trong phần mềm.
        var notes = await Read(await Send(client, HttpMethod.Get, "/api/notifications", admin));
        Assert.Contains(notes.EnumerateArray(), n => n.GetProperty("message").GetString()!.Contains("kt.hoa"));

        // Hộp thư lỗi: báo không gửi được, không lưu mã.
        mail.Fail = true;
        Assert.Equal((HttpStatusCode)502, (await Send(client, HttpMethod.Post, "/api/auth/otp/request", null, new { username = "admin" })).StatusCode);
    }

    [Fact]
    public async Task Five_Wrong_Codes_Cancel_The_Otp()
    {
        var mail = new FakeSender();
        using var factory = new ApiFactory(services: s => { s.RemoveAll<IEmailSender>(); s.AddSingleton<IEmailSender>(mail); });
        await factory.EnsureDatabaseAsync();
        using (var scope = factory.Services.CreateScope())
            Assert.True(await DatabaseSetup.SeedDefaultAdminAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>()));
        var client = factory.CreateClient();
        var first = await Login(client, "admin", "Admin");
        await Send(client, HttpMethod.Post, "/api/auth/change-password", first, new { currentPassword = "Admin", newPassword = AdminPassword });
        var admin = await Login(client, "admin", AdminPassword);
        await Send(client, HttpMethod.Put, "/api/admin/settings/email", admin, new { host = "mail.congty.vn", port = 465, security = "ssl", username = "", password = "", fromAddress = "noreply@congty.vn" });
        var me = await Read(await Send(client, HttpMethod.Get, "/api/auth/me", admin));
        await Send(client, HttpMethod.Put, $"/api/admin/users/{me.GetProperty("id").GetGuid()}/email", admin, new { email = "kt@congty.vn" });

        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/auth/otp/request", null, new { username = "admin" })).StatusCode);
        var code = mail.LastCode();
        var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
            Assert.Equal((HttpStatusCode)422, (await Send(client, HttpMethod.Post, "/api/auth/otp/reset", null, new { username = "admin", code = wrong, newPassword = StaffNew })).StatusCode);
        var afterCancel = await Send(client, HttpMethod.Post, "/api/auth/otp/reset", null, new { username = "admin", code, newPassword = StaffNew });
        Assert.Equal((HttpStatusCode)422, afterCancel.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/auth/login", null, new { username = "admin", password = AdminPassword })).StatusCode);
    }

    private static async Task<string> Login(HttpClient client, string username, string password)
    {
        var r = await Send(client, HttpMethod.Post, "/api/auth/login", null, new { username, password });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await Read(r)).GetProperty("token").GetString()!;
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> Read(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
}
