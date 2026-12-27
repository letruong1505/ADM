using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace AssetManager.Api.Tests;

public sealed class WorkflowTests
{
    private const string AdminPassword = "Admin#2026Strong";
    private const string TempPassword = "Temp#2026Strong";
    private const string NewPassword = "Ketoan#2026Strong";

    [Fact]
    public async Task Setup_Scope_Roles_And_Transfer_Workflow_Hold_Over_Http()
    {
        using var factory = new ApiFactory();
        await factory.EnsureDatabaseAsync();
        var client = factory.CreateClient();

        // 1. Thiết lập lần đầu một lần duy nhất.
        var setup = await Send(client, HttpMethod.Post, "/api/setup", null, new
        {
            fullName = "Quản trị", username = "admin", email = "admin@example.vn", password = AdminPassword
        });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var recovery = (await ReadAsync(setup)).GetProperty("recoveryKey").GetString();
        Assert.False(string.IsNullOrEmpty(recovery));

        var again = await Send(client, HttpMethod.Post, "/api/setup", null, new
        {
            fullName = "Khác", username = "admin2", email = "x@example.vn", password = AdminPassword
        });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var admin = await LoginAsync(client, "admin", AdminPassword);
        Assert.False(admin.MustChange);

        // 2. Quản trị viên tạo hai chi nhánh và hai kế toán có tài khoản tạm thời.
        var hn = await CreateBranchAsync(client, admin.Token, "HN", "Hà Nội");
        var dn = await CreateBranchAsync(client, admin.Token, "DN", "Đà Nẵng");
        await CreateUserAsync(client, admin.Token, "ketoan.hn", "Accountant", hn);
        await CreateUserAsync(client, admin.Token, "ketoan.dn", "Accountant", dn);

        // 3. Tài khoản tạm thời bị buộc đổi mật khẩu trước khi làm việc.
        var hnAcc = await LoginAsync(client, "ketoan.hn", TempPassword);
        Assert.True(hnAcc.MustChange);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Get, "/api/assets", hnAcc.Token)).StatusCode);

        var changed = await Send(client, HttpMethod.Post, "/api/auth/change-password", hnAcc.Token,
            new { currentPassword = TempPassword, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/assets", hnAcc.Token)).StatusCode);

        var dnAcc = await LoginAsync(client, "ketoan.dn", TempPassword);
        await Send(client, HttpMethod.Post, "/api/auth/change-password", dnAcc.Token,
            new { currentPassword = TempPassword, newPassword = NewPassword });
        dnAcc = await LoginAsync(client, "ketoan.dn", NewPassword);

        // 4. Chỉ kế toán trưởng (phạm vi toàn bộ) quản trị tài khoản; kế toán chi nhánh không tự cấp quyền được.
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Get, "/api/admin/users", hnAcc.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/admin/users", admin.Token)).StatusCode);

        // 5. Phạm vi chi nhánh: kế toán HN không thấy tài sản của DN.
        var dnAsset = await CreateAssetAsync(client, dnAcc.Token, "DN-TSCD-000001", "Máy in", dn);
        var hnAsset = await CreateAssetAsync(client, hnAcc.Token, "HN-TSCD-000001", "Máy lạnh", hn);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, HttpMethod.Get, $"/api/assets/{dnAsset}", hnAcc.Token)).StatusCode);
        var hnList = await ReadAsync(await Send(client, HttpMethod.Get, "/api/assets", hnAcc.Token));
        Assert.Equal(1, hnList.GetArrayLength());

        // 6. Kế toán HN không được tạo tài sản của chi nhánh khác.
        var wrongBranch = await Send(client, HttpMethod.Post, "/api/assets", hnAcc.Token, new
        {
            code = "DN-TSCD-000002", name = "Bàn", ownerBranchId = dn, cost = 1_000_000, usefulLifeMonths = 36,
            depreciationStart = "2026-01-01"
        });
        Assert.Equal(HttpStatusCode.Forbidden, wrongBranch.StatusCode);

        // 7. Điều chuyển HN → DN theo đúng luồng: kế toán gửi lập, xuất; kế toán nhận xác nhận và hoàn tất.
        var transferId = (await ReadAsync(await Send(client, HttpMethod.Post, "/api/transfers", hnAcc.Token, new
        {
            number = "DC-2026-0001", kind = "CrossBranch", fromBranchId = hn, toBranchId = dn,
            toDepartmentId = (Guid?)null, reason = "Chuyển kho", effectiveDate = "2026-11-28"
        }))).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, $"/api/transfers/{transferId}/assets", hnAcc.Token,
            new { assetId = hnAsset })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, $"/api/transfers/{transferId}/submit", hnAcc.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, $"/api/transfers/{transferId}/dispatch", hnAcc.Token,
            new { date = "2026-11-28" })).StatusCode);

        // Bên gửi không được xác nhận nhận hàng.
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Post, $"/api/transfers/{transferId}/arrived", hnAcc.Token)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, $"/api/transfers/{transferId}/arrived", dnAcc.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, $"/api/transfers/{transferId}/receive", dnAcc.Token,
            new { assetId = hnAsset })).StatusCode);
        var completed = await Send(client, HttpMethod.Post, $"/api/transfers/{transferId}/complete", dnAcc.Token,
            new { date = "2026-11-28" });
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        Assert.Equal("Completed", (await ReadAsync(completed)).GetProperty("status").GetString());

        // Tài sản đã chuyển sang DN, chi nhánh sở hữu vẫn là HN.
        var moved = await ReadAsync(await Send(client, HttpMethod.Get, $"/api/assets/{hnAsset}", dnAcc.Token));
        Assert.Equal(dn, moved.GetProperty("currentBranchId").GetGuid());
        Assert.Equal(hn, moved.GetProperty("ownerBranchId").GetGuid());

        // 8. Nhật ký kiểm toán có ghi nhận và kế toán xem được.
        var audit = await Send(client, HttpMethod.Get, "/api/admin/audit", admin.Token);
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        Assert.True((await ReadAsync(audit)).GetArrayLength() > 0);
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
