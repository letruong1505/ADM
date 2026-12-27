using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AssetManager.Api.Licensing;
using AssetManager.Data;
using AssetManager.Domain;
using Microsoft.Extensions.DependencyInjection;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace AssetManager.Api.Tests;

/// <summary>Các tính năng cho chuỗi Bar, KTV: tài khoản mặc định, tỉnh, vị trí, nhà cung cấp, mã tự sinh, cảnh báo, bản quyền.</summary>
public sealed class BarKtvTests
{
    private const string NewPassword = "Ketoan#2026Strong";
    private const string TempPassword = "Temp#2026Strong";

    [Fact]
    public async Task Default_Admin_Province_Scope_Codes_Alerts_Work_Over_Http()
    {
        using var factory = new ApiFactory();
        await factory.EnsureDatabaseAsync();
        using (var scope = factory.Services.CreateScope())
            Assert.True(await DatabaseSetup.SeedDefaultAdminAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>()));
        var client = factory.CreateClient();

        // Tài khoản mặc định admin/Admin, bị buộc đổi mật khẩu, nhận mã khôi phục khi đổi.
        var first = await LoginAsync(client, "admin", "Admin");
        Assert.True(first.MustChange);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Get, "/api/org", first.Token)).StatusCode);
        var changed = await Send(client, HttpMethod.Post, "/api/auth/change-password", first.Token,
            new { currentPassword = "Admin", newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.False(string.IsNullOrEmpty((await ReadAsync(changed)).GetProperty("recoveryKey").GetString()));
        var admin = await LoginAsync(client, "admin", NewPassword);
        Assert.False(admin.MustChange);

        // Tạo tỉnh bằng nút +, rồi chi nhánh trong tỉnh, rồi tầng và phòng.
        var dnProvince = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/provinces", admin.Token, new { code = "DN", name = "Đà Nẵng" }));
        var naProvince = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/provinces", admin.Token, new { code = "NA", name = "Nghệ An" }));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(client, HttpMethod.Post, "/api/admin/provinces", admin.Token, new { code = "dn", name = "Trùng" })).StatusCode);
        var lv01 = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/branches", admin.Token,
            new { code = "LV01", name = "Las Vegas 1", provinceId = dnProvince, address = "Đà Nẵng" }));
        var na01 = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/branches", admin.Token,
            new { code = "NA01", name = "Vinh 1", provinceId = naProvince }));
        var floor2 = await IdOf(await Send(client, HttpMethod.Post, $"/api/branches/{lv01}/locations", admin.Token, new { name = "Tầng 2", kind = "Floor" }));
        var vip3 = await IdOf(await Send(client, HttpMethod.Post, $"/api/branches/{lv01}/locations", admin.Token, new { name = "VIP 3", kind = "Room", parentId = floor2 }));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(client, HttpMethod.Post, $"/api/branches/{lv01}/locations", admin.Token,
            new { name = "VIP 3", kind = "Room", parentId = floor2 })).StatusCode);

        // Nhà cung cấp và thiết bị có mã tự sinh, bảo hành, gán vào phòng VIP 3.
        var supplier = await IdOf(await Send(client, HttpMethod.Post, "/api/suppliers", admin.Token,
            new { name = "Âm thanh Miền Trung", phone = "0900000000", contactName = "Anh Bình" }));
        var created = await Send(client, HttpMethod.Post, "/api/assets", admin.Token, new
        {
            code = (string?)null, name = "Loa sub 18 inch", ownerBranchId = lv01, cost = 45_000_000, usefulLifeMonths = 60,
            depreciationStart = "2026-03-01", departmentId = vip3,
            details = new
            {
                category = "AT", accountingKind = "FixedAsset", model = "SUB18", serialNumber = "SN-001", quantity = 1,
                supplierId = supplier, invoiceNumber = "0001234", purchaseDate = "2026-03-01", warrantyMonths = 12
            }
        });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var asset = await ReadAsync(created);
        Assert.Equal("AT-26-00001", asset.GetProperty("code").GetString());
        Assert.Equal(vip3, asset.GetProperty("departmentId").GetGuid());
        Assert.Equal("2027-02-28", asset.GetProperty("warrantyEnd").GetString());

        var second = await ReadAsync(await Send(client, HttpMethod.Post, "/api/assets", admin.Token, new
        {
            name = "Micro không dây", ownerBranchId = lv01, cost = 6_000_000, usefulLifeMonths = 24, depreciationStart = "2024-01-01",
            details = new { category = "AT", accountingKind = "Tool", quantity = 2, warrantyMonths = 0 }
        }));
        Assert.Equal("AT-24-00001", second.GetProperty("code").GetString());

        // Công cụ dụng cụ không phân bổ quá 36 tháng.
        var tooLong = await Send(client, HttpMethod.Post, "/api/assets", admin.Token, new
        {
            name = "Sofa", ownerBranchId = lv01, cost = 9_000_000, usefulLifeMonths = 48, depreciationStart = "2026-01-01",
            details = new { category = "NT", accountingKind = "Tool", quantity = 1, warrantyMonths = 0 }
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLong.StatusCode);

        // Quét mã vạch: tìm theo mã hoặc serial.
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/assets/by-code/at-26-00001", admin.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/assets/by-code/SN-001", admin.Token)).StatusCode);

        // Cảnh báo: micro mua 01/2024 phân bổ 24 tháng đã hết phân bổ.
        var alerts = await ReadAsync(await Send(client, HttpMethod.Get, "/api/alerts", admin.Token));
        Assert.Contains(alerts.EnumerateArray(), a => a.GetProperty("code").GetString() == "AT-24-00001"
                                                      && a.GetProperty("kind").GetString() == "DepreciationEnded");

        // Kế toán tỉnh Nghệ An chỉ thấy chi nhánh Nghệ An, kể cả chi nhánh tạo sau.
        var userResp = await Send(client, HttpMethod.Post, "/api/admin/users", admin.Token, new
        {
            fullName = "Kế toán Nghệ An", username = "kt.na", email = "kt.na@example.vn", role = "Accountant", allBranches = false,
            branchIds = Array.Empty<Guid>(), provinceIds = new[] { naProvince }, temporaryPassword = TempPassword
        });
        Assert.Equal(HttpStatusCode.OK, userResp.StatusCode);
        var na02 = await IdOf(await Send(client, HttpMethod.Post, "/api/admin/branches", admin.Token,
            new { code = "NA02", name = "Vinh 2", provinceId = naProvince }));
        var naTemp = await LoginAsync(client, "kt.na", TempPassword);
        await Send(client, HttpMethod.Post, "/api/auth/change-password", naTemp.Token, new { currentPassword = TempPassword, newPassword = NewPassword });
        var na = await LoginAsync(client, "kt.na", NewPassword);
        var org = await ReadAsync(await Send(client, HttpMethod.Get, "/api/org", na.Token));
        var codes = org.GetProperty("branches").EnumerateArray().Select(b => b.GetProperty("code").GetString()).ToList();
        Assert.Equal(new[] { "NA01", "NA02" }, codes);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, HttpMethod.Get, "/api/assets/by-code/AT-26-00001", na.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, HttpMethod.Post, "/api/admin/provinces", na.Token, new { code = "HN", name = "Hà Nội" })).StatusCode);
        Assert.NotEqual(Guid.Empty, na01);
        Assert.NotEqual(Guid.Empty, na02);
    }

    [Fact]
    public async Task License_Signature_Product_Machine_And_ReadOnly_After_Trial()
    {
        var gen = new Ed25519KeyPairGenerator();
        gen.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var pair = gen.GenerateKeyPair();
        var pub = Convert.ToBase64String(((Ed25519PublicKeyParameters)pair.Public).GetEncoded());
        var priv = (Ed25519PrivateKeyParameters)pair.Private;

        using var factory = new ApiFactory(new Dictionary<string, string?> { ["License:PublicKey"] = pub });
        await factory.EnsureDatabaseAsync();
        using (var scope = factory.Services.CreateScope())
            await DatabaseSetup.SeedDefaultAdminAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        var client = factory.CreateClient();
        var first = await LoginAsync(client, "admin", "Admin");
        await Send(client, HttpMethod.Post, "/api/auth/change-password", first.Token, new { currentPassword = "Admin", newPassword = NewPassword });
        var admin = await LoginAsync(client, "admin", NewPassword);

        var status = await ReadAsync(await Send(client, HttpMethod.Get, "/api/license", admin.Token));
        Assert.Equal("trial", status.GetProperty("state").GetString());
        var machine = status.GetProperty("machine").GetString()!;
        Assert.Matches("^[A-Z2-7]{4}-[A-Z2-7]{4}-[A-Z2-7]{4}-[A-Z2-7]{4}$", machine);

        // Mã của sản phẩm khác (Digital Shop) và mã cho máy khác bị từ chối.
        var shopKey = Sign(priv, new { v = 1, id = "NL-1", m = machine, shop = "X", plan = "hddt", iss = "2026-12-27" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(client, HttpMethod.Post, "/api/license/activate", admin.Token, new { key = shopKey })).StatusCode);
        var otherMachine = Sign(priv, new { v = 1, id = "NL-2", m = "AAAA-BBBB-CCCC-DDDD", shop = "X", prod = "adm", iss = "2026-12-27" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(client, HttpMethod.Post, "/api/license/activate", admin.Token, new { key = otherMachine })).StatusCode);

        // Hết dùng thử: chỉ xem.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.Settings.FindAsync("lic.trialStart");
            row!.Value = DateTimeOffset.UtcNow.AddDays(-40).ToUnixTimeSeconds().ToString();
            await db.SaveChangesAsync();
        }
        var blocked = await Send(client, HttpMethod.Post, "/api/admin/provinces", admin.Token, new { code = "DN", name = "Đà Nẵng" });
        Assert.Equal(HttpStatusCode.PaymentRequired, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/org", admin.Token)).StatusCode);

        // Kích hoạt đúng mã (2 chi nhánh): ghi lại được, chi nhánh thứ 3 bị chặn theo gói.
        var good = Sign(priv, new { v = 1, id = "NL-3", m = machine, shop = "Las Vegas", prod = "adm", exp = "2099-12-31", iss = "2026-12-27", br = 2 });
        var activated = await Send(client, HttpMethod.Post, "/api/license/activate", admin.Token, new { key = good });
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        Assert.Equal("active", (await ReadAsync(activated)).GetProperty("state").GetString());
        await Send(client, HttpMethod.Post, "/api/admin/branches", admin.Token, new { code = "B1", name = "Một" });
        await Send(client, HttpMethod.Post, "/api/admin/branches", admin.Token, new { code = "B2", name = "Hai" });
        Assert.Equal(HttpStatusCode.PaymentRequired, (await Send(client, HttpMethod.Post, "/api/admin/branches", admin.Token, new { code = "B3", name = "Ba" })).StatusCode);
    }

    private static string Sign(Ed25519PrivateKeyParameters priv, object payload)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        var signer = new Ed25519Signer();
        signer.Init(true, priv);
        signer.BlockUpdate(bytes, 0, bytes.Length);
        return "DS1." + B64Url(bytes) + "." + B64Url(signer.GenerateSignature());
    }

    private static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task<Guid> IdOf(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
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
