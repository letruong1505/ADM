using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AssetManager.Data;
using Microsoft.Extensions.DependencyInjection;

namespace AssetManager.Api.Tests;

/// <summary>Chọn quyền khi tạo tài khoản, và phiếu thông báo điều chuyển nội bộ giữa các phòng trong một chi nhánh.</summary>
public sealed class PermissionInternalTransferTests
{
    private const string AdminPassword = "Ketoan#2026Strong";
    private const string Temp = "Temp#2026Strong!";
    private const string NewPass = "Moi#2026Strong!x";

    [Fact]
    public async Task Permissions_Limit_Actions_And_Internal_Notice_Moves_Assets_And_Notifies()
    {
        using var factory = new ApiFactory();
        await factory.EnsureDatabaseAsync();
        using (var scope = factory.Services.CreateScope())
            Assert.True(await DatabaseSetup.SeedDefaultAdminAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>()));
        var client = factory.CreateClient();
        var first = await Login(client, "admin", "Admin");
        await Send(client, HttpMethod.Post, "/api/auth/change-password", first, new { currentPassword = "Admin", newPassword = AdminPassword });
        var admin = await Login(client, "admin", AdminPassword);

        var province = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/provinces", admin, new { code = "DN", name = "Đà Nẵng" }));
        var lv01 = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/branches", admin, new { code = "LV01", name = "Las Vegas 1", provinceId = province }));
        var lv02 = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/branches", admin, new { code = "LV02", name = "Las Vegas 2", provinceId = province }));
        var floor = await IdOf(await Send(client, HttpMethod.Post, $"/api/branches/{lv01}/locations", admin, new { name = "Tầng 2", kind = "Floor" }));
        var vip3 = await IdOf(await Send(client, HttpMethod.Post, $"/api/branches/{lv01}/locations", admin, new { name = "VIP 3", kind = "Room", parentId = floor }));
        var vip5 = await IdOf(await Send(client, HttpMethod.Post, $"/api/branches/{lv01}/locations", admin, new { name = "VIP 5", kind = "Room", parentId = floor }));
        var loa = await IdOf(await Send(client, HttpMethod.Post, "/api/assets", admin, new
        {
            code = (string?)null, name = "Loa sub 18 inch", ownerBranchId = lv01, cost = 45_000_000, usefulLifeMonths = 60,
            depreciationStart = "2026-03-01", departmentId = vip3, details = new { category = "AT", accountingKind = "FixedAsset", quantity = 1 }
        }));

        // Kế toán chỉ được cấp quyền điều chuyển nội bộ, theo chi nhánh LV01.
        var created = await Send(client, HttpMethod.Post, "/api/admin/users", admin, new
        {
            fullName = "Trần Văn Nam", username = "kt.nam", email = (string?)null, role = "Accountant", allBranches = false,
            branchIds = new[] { lv01 }, provinceIds = Array.Empty<Guid>(), temporaryPassword = Temp, permissions = new[] { "internal" }
        });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var view = (await Read(created)).GetProperty("user");
        Assert.Equal(new[] { "internal" }, view.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()).ToArray());
        // Quyền không có trong danh sách bị từ chối.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(client, HttpMethod.Post, "/api/admin/users", admin, new
        {
            fullName = "X", username = "kt.x", role = "Accountant", allBranches = true, temporaryPassword = Temp, permissions = new[] { "xoa-het" }
        })).StatusCode);
        // Một kế toán khác của LV01 (quyền mặc định) để nhận thông báo.
        var other = await IdOf2(await Send(client, HttpMethod.Post, "/api/admin/users", admin, new
        {
            fullName = "Lê Thị Hoa", username = "kt.hoa", role = "Accountant", allBranches = false, branchIds = new[] { lv01 }, temporaryPassword = Temp
        }));

        var temp = await Login(client, "kt.nam", Temp);
        await Send(client, HttpMethod.Post, "/api/auth/change-password", temp, new { currentPassword = Temp, newPassword = NewPass });
        var nam = await Login(client, "kt.nam", NewPass);

        // Không có quyền tài sản, nhà cung cấp, điều chuyển liên chi nhánh.
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Post, "/api/assets", nam, new
        {
            name = "Tivi", ownerBranchId = lv01, cost = 1_000_000, usefulLifeMonths = 12, depreciationStart = "2026-03-01"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Post, "/api/suppliers", nam, new { name = "NCC" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Post, "/api/transfers", nam, new
        {
            number = "DC-2026-0001", kind = "CrossBranch", fromBranchId = lv01, toBranchId = lv02, reason = "Mở quán", effectiveDate = "2026-12-30"
        })).StatusCode);

        // Lập phiếu thông báo điều chuyển nội bộ VIP 3 → VIP 5, thêm loa, rồi thông báo.
        var notice = await IdOf(await Send(client, HttpMethod.Post, "/api/transfers", nam, new
        {
            number = "NB-2026-0001", kind = "Internal", fromBranchId = lv01, toBranchId = lv01, toDepartmentId = vip5,
            reason = "Đổi loa cho phòng VIP 5", effectiveDate = "2026-12-30"
        }));
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, $"/api/transfers/{notice}/assets", nam, new { assetId = loa })).StatusCode);
        var announced = await Send(client, HttpMethod.Post, $"/api/transfers/{notice}/announce", nam, new { date = "2026-12-30" });
        Assert.Equal(HttpStatusCode.OK, announced.StatusCode);
        var t = await Read(announced);
        Assert.Equal("Completed", t.GetProperty("status").GetString());
        Assert.Equal(vip3, t.GetProperty("lines")[0].GetProperty("fromDepartmentId").GetGuid());
        Assert.Equal("Loa sub 18 inch", t.GetProperty("lines")[0].GetProperty("assetName").GetString());

        var asset = await Read(await Send(client, HttpMethod.Get, $"/api/assets/{loa}", admin));
        Assert.Equal(vip5, asset.GetProperty("departmentId").GetGuid());
        Assert.Equal("InUse", asset.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, asset.GetProperty("activeTransferId").ValueKind);

        // Thông báo lần hai bị từ chối; kế toán trưởng và kế toán LV01 khác nhận thông báo, người lập không nhận.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(client, HttpMethod.Post, $"/api/transfers/{notice}/announce", nam, new { date = "2026-12-30" })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var recipients = db.Notifications.Where(n => n.Message.Contains("NB-2026-0001")).Select(n => n.RecipientUserId).ToList();
            Assert.Contains(other, recipients);
            Assert.Equal(2, recipients.Count);
            Assert.Contains("VIP 5", db.Notifications.First(n => n.Message.Contains("NB-2026-0001")).Message);
        }

        // Kế toán trưởng sửa quyền: bỏ quyền nội bộ thì không lập phiếu nội bộ được nữa.
        var namId = view.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Put, $"/api/admin/users/{namId}/access", admin, new
        {
            role = "Accountant", allBranches = false, branchIds = new[] { lv01 }, provinceIds = Array.Empty<Guid>(), permissions = new[] { "assets" }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Post, "/api/transfers", nam, new
        {
            number = "NB-2026-0002", kind = "Internal", fromBranchId = lv01, toBranchId = lv01, toDepartmentId = vip3, reason = "Trả lại", effectiveDate = "2026-12-30"
        })).StatusCode);
    }

    [Fact]
    public async Task Operations_Log_Repair_Takes_Asset_Out_And_Back_And_Needs_Permission()
    {
        using var factory = new ApiFactory();
        await factory.EnsureDatabaseAsync();
        using (var scope = factory.Services.CreateScope())
            Assert.True(await DatabaseSetup.SeedDefaultAdminAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>()));
        var client = factory.CreateClient();
        var first = await Login(client, "admin", "Admin");
        await Send(client, HttpMethod.Post, "/api/auth/change-password", first, new { currentPassword = "Admin", newPassword = AdminPassword });
        var admin = await Login(client, "admin", AdminPassword);

        var province = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/provinces", admin, new { code = "DN", name = "Đà Nẵng" }));
        var lv01 = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/branches", admin, new { code = "LV01", name = "Las Vegas 1", provinceId = province }));
        var supplier = await IdOf(await Send(client, HttpMethod.Post, "/api/suppliers", admin, new { name = "Điện lạnh Hòa Khánh" }));
        var ac = await IdOf(await Send(client, HttpMethod.Post, "/api/assets", admin, new
        {
            code = (string?)null, name = "Điều hòa âm trần 36.000 BTU", ownerBranchId = lv01, cost = 42_000_000, usefulLifeMonths = 60,
            depreciationStart = "2026-03-01", details = new { category = "DL", accountingKind = "FixedAsset", quantity = 1 }
        }));

        // Thay linh kiện mà không ghi tên linh kiện: bị từ chối.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(client, HttpMethod.Post, "/api/maintenance", admin, new
        {
            assetId = ac, kind = "PartReplacement", startDate = "2026-12-30", description = "Thay quạt", cost = 0, outOfService = false
        })).StatusCode);

        // Mang đi sửa: thiết bị chuyển sang Đang sửa.
        var rec = await Read(await Send(client, HttpMethod.Post, "/api/maintenance", admin, new
        {
            assetId = ac, kind = "Repair", startDate = "2026-12-30", description = "Không lạnh, xì gas", parts = (string?)null, cost = 1_500_000,
            supplierId = supplier, underWarranty = false, invoiceNumber = "0004567", outOfService = true,
            reportedBy = "Tuấn - quản lý ca", detail = "Phòng VIP 3 không lạnh từ tối 29/12. Kiểm tra thấy xì gas ở mối hàn ống đồng dàn nóng."
        }));
        Assert.Equal("InProgress", rec.GetProperty("status").GetString());
        Assert.Equal("SC-2026-0001", rec.GetProperty("number").GetString());
        Assert.Equal("Tuấn - quản lý ca", rec.GetProperty("reportedBy").GetString());
        Assert.StartsWith("Phòng VIP 3", rec.GetProperty("detail").GetString());
        Assert.Equal("Repair", (await Read(await Send(client, HttpMethod.Get, $"/api/assets/{ac}", admin))).GetProperty("status").GetString());

        var done = await Send(client, HttpMethod.Post, $"/api/maintenance/{rec.GetProperty("id").GetGuid()}/complete", admin,
            new { endDate = "2027-01-02", result = "Nạp gas, hàn ống đồng", cost = 1_800_000 });
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        var d = await Read(done);
        Assert.Equal("Done", d.GetProperty("status").GetString());
        Assert.Equal(1_800_000m, d.GetProperty("cost").GetDecimal());
        // Sửa xong: trở lại trạng thái trước khi mang đi (thiết bị này đang ở kho chung).
        Assert.Equal("InStock", (await Read(await Send(client, HttpMethod.Get, $"/api/assets/{ac}", admin))).GetProperty("status").GetString());

        var history = await Read(await Send(client, HttpMethod.Get, $"/api/maintenance?assetId={ac}", admin));
        Assert.Equal(1, history.GetArrayLength());
        Assert.Equal("Điều hòa âm trần 36.000 BTU", history[0].GetProperty("assetName").GetString());

        // Tài khoản không có quyền Vận hành: xem được, không ghi được.
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, "/api/admin/users", admin, new
        {
            fullName = "Kế toán xem", username = "kt.xem", role = "Accountant", allBranches = false, branchIds = new[] { lv01 },
            temporaryPassword = Temp, permissions = new[] { "assets" }
        })).StatusCode);
        var t = await Login(client, "kt.xem", Temp);
        await Send(client, HttpMethod.Post, "/api/auth/change-password", t, new { currentPassword = Temp, newPassword = NewPass });
        var viewer = await Login(client, "kt.xem", NewPass);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/maintenance", viewer)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Post, "/api/maintenance", viewer, new
        {
            assetId = ac, kind = "Maintenance", startDate = "2027-01-05", description = "Vệ sinh định kỳ", cost = 300_000, outOfService = false
        })).StatusCode);
    }

    private static async Task<Guid> IdOf(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return (await Read(r)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> IdOf2(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return (await Read(r)).GetProperty("user").GetProperty("id").GetGuid();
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
