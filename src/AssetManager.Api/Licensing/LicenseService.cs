using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AssetManager.Data;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace AssetManager.Api.Licensing;

/// <summary>
/// Bản quyền theo cùng cách của Digital Shop:
/// - Mã máy: băm từ MachineGuid của máy chủ (máy chạy dịch vụ và giữ dữ liệu), máy kế toán không tính.
/// - Mã kích hoạt: "DS1." + base64url(JSON) + "." + base64url(chữ ký Ed25519) do Worker bản quyền ký.
///   Phần mềm chỉ có khóa công khai nên không tự làm mã giả được.
/// - Chưa kích hoạt: dùng thử đầy đủ 15 ngày. Hết hạn hoặc bị thu hồi: chỉ xem, không khóa dữ liệu.
/// - Kích hoạt từ xa: máy chủ tự hỏi Worker (/api/claim) theo mã máy, nhận mã mới khi anh cấp hoặc gia hạn.
/// </summary>
public sealed class LicenseOptions
{
    public string Server { get; set; } = "https://namlinh-banquyen.namlinh.workers.dev";

    /// <summary>Trang mua bản quyền trên website công ty; nút "Mở trang mua bản quyền" mở trang này kèm mã máy.</summary>
    public string BuyPage { get; set; } = "https://namlinh.com.vn/mua.html";
    public string Product { get; set; } = "adm";
    public string PublicKey { get; set; } = "liHb941iLYtHy190MziQp1H4xUOG/JeGXEBWrK+dqk0=";
    public int TrialDays { get; set; } = 15;

    /// <summary>Tắt kiểm tra bản quyền (chỉ dùng cho kiểm thử tự động).</summary>
    public bool Disabled { get; set; }
}

public sealed class LicensePayload
{
    [JsonPropertyName("v")] public int V { get; set; }
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("m")] public string Machine { get; set; } = string.Empty;
    [JsonPropertyName("shop")] public string Shop { get; set; } = string.Empty;
    [JsonPropertyName("mst")] public string? Mst { get; set; }
    [JsonPropertyName("plan")] public string? Plan { get; set; }
    [JsonPropertyName("exp")] public string? Exp { get; set; }
    [JsonPropertyName("iss")] public string? Iss { get; set; }
    [JsonPropertyName("prod")] public string? Prod { get; set; }

    /// <summary>Số chi nhánh tối đa theo gói; 0 hoặc trống là không giới hạn.</summary>
    [JsonPropertyName("br")] public int? Branches { get; set; }
}

public sealed record LicenseStatus(
    string State, string Machine, int DaysLeft, string? TrialEnd, bool CanWrite, string? LicenseId,
    string? Customer, string? Expires, int? BranchLimit, string? Note, string? RevokeOn, string BuyUrl);

public sealed class LicenseException(string message) : Exception(message);

public sealed class LicenseService(AppDbContext db, LicenseOptions options, TimeProvider clock)
{
    private const string KeyTrialStart = "lic.trialStart";
    private const string KeyLastSeen = "lic.lastSeen";
    private const string KeyLicense = "lic.key";
    private const string KeyRevoked = "lic.revoked";
    private const string KeyRevokedEff = "lic.revokedEff";

    public string MachineCode => MachineId.Code;

    public async Task<LicenseStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var machine = MachineCode;
        var buyUrl = $"{options.BuyPage}?sp={Uri.EscapeDataString(options.Product)}&may={Uri.EscapeDataString(machine)}#qlts";
        if (options.Disabled)
            return new LicenseStatus("active", machine, 0, null, true, null, null, null, null, "Kiểm tra bản quyền đang tắt.", null, buyUrl);

        var map = await db.Settings.Where(s => s.Key.StartsWith("lic.")).ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var lastSeen = map.TryGetValue(KeyLastSeen, out var ls) && long.TryParse(ls, out var l) ? l : 0;
        // Chống lùi đồng hồ: dùng mốc lớn nhất từng thấy.
        var effectiveNow = Math.Max(now, lastSeen);
        if (effectiveNow > lastSeen + 3600)
            await SetAsync(KeyLastSeen, effectiveNow.ToString(CultureInfo.InvariantCulture), ct);

        long trialStart;
        if (map.TryGetValue(KeyTrialStart, out var ts) && long.TryParse(ts, out var t))
            trialStart = t;
        else
        {
            trialStart = effectiveNow;
            await SetAsync(KeyTrialStart, trialStart.ToString(CultureInfo.InvariantCulture), ct);
        }
        await db.SaveChangesAsync(ct);

        var today = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(effectiveNow).ToOffset(TimeSpan.FromHours(7)).DateTime);
        string? note = null;

        if (map.TryGetValue(KeyLicense, out var key) && !string.IsNullOrWhiteSpace(key))
        {
            try
            {
                var lic = Parse(key);
                if (lic.Machine.Replace("-", "") != machine.Replace("-", ""))
                    throw new LicenseException("Mã kích hoạt cấp cho máy khác (mã máy không khớp).");

                string? revokeOn = null;
                var revoked = map.TryGetValue(KeyRevoked, out var r) && r == lic.Id;
                if (revoked && map.TryGetValue(KeyRevokedEff, out var e) && long.TryParse(e, out var eff))
                {
                    if (effectiveNow >= eff)
                        return new LicenseStatus("revoked", machine, 0, null, false, lic.Id, lic.Shop, lic.Exp, lic.Branches,
                            "Bản quyền đã bị thu hồi. Phần mềm chỉ cho xem và xuất dữ liệu.", null, buyUrl);
                    revokeOn = DateTimeOffset.FromUnixTimeSeconds(eff).ToString("o", CultureInfo.InvariantCulture);
                }

                if (!string.IsNullOrEmpty(lic.Exp) && DateOnly.TryParseExact(lic.Exp, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exp))
                {
                    if (today > exp)
                        return new LicenseStatus("expired", machine, 0, null, false, lic.Id, lic.Shop, lic.Exp, lic.Branches,
                            "Bản quyền đã hết hạn. Gia hạn để tiếp tục ghi dữ liệu; dữ liệu cũ vẫn xem được.", null, buyUrl);
                    return new LicenseStatus("active", machine, exp.DayNumber - today.DayNumber, null, true, lic.Id, lic.Shop, lic.Exp,
                        lic.Branches, null, revokeOn, buyUrl);
                }
                return new LicenseStatus("active", machine, 0, null, true, lic.Id, lic.Shop, null, lic.Branches, null, revokeOn, buyUrl);
            }
            catch (LicenseException ex)
            {
                note = ex.Message;
            }
        }

        var trialEnd = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(trialStart).ToOffset(TimeSpan.FromHours(7)).DateTime)
            .AddDays(options.TrialDays);
        var left = trialEnd.DayNumber - today.DayNumber;
        var trialEndText = trialEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return left > 0
            ? new LicenseStatus("trial", machine, left, trialEndText, true, null, null, null, null, note, null, buyUrl)
            : new LicenseStatus("trial-over", machine, 0, trialEndText, false, null, null, null, null,
                note ?? "Hết thời gian dùng thử. Kích hoạt bản quyền để tiếp tục ghi dữ liệu; dữ liệu cũ vẫn xem được.", null, buyUrl);
    }

    /// <summary>Kích hoạt bằng mã dán vào. Kiểm tra chữ ký, sản phẩm và mã máy trước khi lưu.</summary>
    public async Task<LicenseStatus> ActivateAsync(string key, CancellationToken ct = default)
    {
        var clean = string.Concat((key ?? string.Empty).Where(c => !char.IsWhiteSpace(c)));
        var lic = Parse(clean);
        if (lic.Machine.Replace("-", "") != MachineCode.Replace("-", ""))
            throw new LicenseException($"Mã kích hoạt này cấp cho máy {lic.Machine}, không phải máy chủ này ({MachineCode}).");
        await SetAsync(KeyLicense, clean, ct);
        await db.SaveChangesAsync(ct);
        return await GetStatusAsync(ct);
    }

    /// <summary>Hỏi Worker xem máy này đã được cấp mã chưa (kích hoạt từ xa). Trả về true nếu vừa nhận mã mới.</summary>
    public async Task<bool> ClaimAsync(HttpClient http, CancellationToken ct = default)
    {
        if (options.Disabled) return false;
        var url = $"{options.Server}/api/claim?sp={Uri.EscapeDataString(options.Product)}&m={Uri.EscapeDataString(MachineCode)}";
        using var resp = await http.GetAsync(url, ct);
        if (!resp.IsSuccessStatusCode)
            throw new LicenseException("Máy chủ bản quyền chưa trả lời đúng, thử lại sau ít phút.");
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (!root.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) return false;
        if (!root.TryGetProperty("key", out var k) || k.GetString() is not { Length: > 0 } key) return false;

        var current = await db.Settings.FindAsync(new object[] { KeyLicense }, ct);
        if (current?.Value == key) return false;
        await ActivateAsync(key, ct);
        return true;
    }

    /// <summary>Hỏi Worker xem bản quyền đang dùng có bị thu hồi không. Mất mạng thì giữ nguyên trạng thái.</summary>
    public async Task CheckRevocationAsync(HttpClient http, string version, CancellationToken ct = default)
    {
        if (options.Disabled) return;
        var row = await db.Settings.FindAsync(new object[] { KeyLicense }, ct);
        if (row is null || string.IsNullOrWhiteSpace(row.Value)) return;
        LicensePayload lic;
        try { lic = Parse(row.Value); } catch (LicenseException) { return; }

        // Chỉ gửi số bản quyền, mã máy, phiên bản và tên khách trên mã. Không gửi dữ liệu tài sản.
        var body = JsonSerializer.Serialize(new { id = lic.Id, machine = MachineCode, ver = version, shop = lic.Shop });
        using var resp = await http.PostAsync($"{options.Server}/api/check", new StringContent(body, Encoding.UTF8, "application/json"), ct);
        if (!resp.IsSuccessStatusCode) return;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (!root.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) return;
        var revoked = root.TryGetProperty("revoked", out var rv) && rv.GetBoolean();
        var effMs = root.TryGetProperty("effective", out var ef) && ef.TryGetInt64(out var v) ? v : 0;

        var current = await db.Settings.FindAsync(new object[] { KeyRevoked }, ct);
        if (revoked && current?.Value != lic.Id)
        {
            var eff = effMs > 0 ? effMs / 1000 : clock.GetUtcNow().AddHours(24).ToUnixTimeSeconds();
            await SetAsync(KeyRevoked, lic.Id, ct);
            await SetAsync(KeyRevokedEff, eff.ToString(CultureInfo.InvariantCulture), ct);
            await db.SaveChangesAsync(ct);
        }
        else if (!revoked && current?.Value == lic.Id)
        {
            await SetAsync(KeyRevoked, string.Empty, ct);
            await SetAsync(KeyRevokedEff, "0", ct);
            await db.SaveChangesAsync(ct);
        }
    }

    public LicensePayload Parse(string key)
    {
        var parts = key.Split('.');
        if (parts.Length != 3 || parts[0] != "DS1")
            throw new LicenseException("Mã kích hoạt không đúng dạng. Dán đầy đủ mã bắt đầu bằng DS1.");
        byte[] payload, sig;
        try
        {
            payload = Base64Url(parts[1]);
            sig = Base64Url(parts[2]);
        }
        catch (FormatException)
        {
            throw new LicenseException("Mã kích hoạt bị thiếu hoặc sai ký tự. Sao chép lại đầy đủ mã.");
        }

        if (!VerifyEd25519(Convert.FromBase64String(options.PublicKey), payload, sig))
            throw new LicenseException("Mã kích hoạt không hợp lệ (không phải do Nam Linh cấp hoặc đã bị sửa).");

        LicensePayload? lic;
        try { lic = JsonSerializer.Deserialize<LicensePayload>(payload); }
        catch (JsonException) { lic = null; }
        if (lic is null || lic.V != 1)
            throw new LicenseException("Mã kích hoạt không đọc được.");
        if (!string.Equals(lic.Prod, options.Product, StringComparison.OrdinalIgnoreCase))
            throw new LicenseException("Mã kích hoạt này dành cho phần mềm khác, không phải phần mềm quản lý tài sản.");
        return lic;
    }

    public static bool VerifyEd25519(byte[] publicKey, byte[] message, byte[] signature)
    {
        if (publicKey.Length != 32 || signature.Length != 64) return false;
        var verifier = new Ed25519Signer();
        verifier.Init(false, new Ed25519PublicKeyParameters(publicKey, 0));
        verifier.BlockUpdate(message, 0, message.Length);
        return verifier.VerifySignature(signature);
    }

    private static byte[] Base64Url(string s)
    {
        var b = s.Replace('-', '+').Replace('_', '/');
        b += new string('=', (4 - b.Length % 4) % 4);
        return Convert.FromBase64String(b);
    }

    private async Task SetAsync(string key, string value, CancellationToken ct)
    {
        var row = await db.Settings.FindAsync(new object[] { key }, ct);
        if (row is null) db.Settings.Add(new AppSetting(key, value));
        else row.Value = value;
    }
}

/// <summary>Mã máy của máy chủ: 16 ký tự base32 dạng XXXX-XXXX-XXXX-XXXX.</summary>
public static class MachineId
{
    private static readonly Lazy<string> Lazy = new(Compute);

    public static string Code => Lazy.Value;

    private static string Compute()
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("adm-v1|" + Raw()));
        var s = Base32(hash.AsSpan(0, 10));
        return $"{s[..4]}-{s[4..8]}-{s[8..12]}-{s[12..16]}";
    }

    private static string Raw()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                if (key?.GetValue("MachineGuid") is string guid && guid.Length > 0)
                    return "win|" + guid;
            }
            else if (File.Exists("/etc/machine-id"))
            {
                return "linux|" + File.ReadAllText("/etc/machine-id").Trim();
            }
        }
        catch (Exception)
        {
            // Không đọc được: dùng tên máy.
        }
        return "name|" + Environment.MachineName;
    }

    public static string Base32(ReadOnlySpan<byte> data)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) sb.Append(alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }
}
