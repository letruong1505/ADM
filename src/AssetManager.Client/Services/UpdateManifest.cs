using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace AssetManager.Client.Services;

/// <summary>
/// Tệp latest-adm.json do Nam Linh đưa lên máy chủ cập nhật:
/// {product, version, url, sha256, size, notes, sig}; sig là chữ ký Ed25519 của chuỗi product|version|sha256|url.
/// Cùng cách ký với Digital Shop; khóa ký riêng, khác khóa bản quyền.
/// </summary>
public sealed record UpdateManifest(string Product, string Version, string Url, string Sha256, long Size, string Notes, string Sig)
{
    public const string ProductCode = "adm";
    public const long MaxSize = 600L * 1024 * 1024;

    public static UpdateManifest Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        string S(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var size = r.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number ? sz.GetInt64() : 0;
        return new UpdateManifest(S("product"), S("version"), S("url"), S("sha256").ToLowerInvariant(), size, S("notes"), S("sig"));
    }

    /// <summary>Lỗi tiếng Việt nếu tệp không đáng tin; null nếu chữ ký và các trường đều đúng.</summary>
    public string? Verify(string publicKeyBase64)
    {
        if (Product != ProductCode) return "Tệp cập nhật không dành cho phần mềm này.";
        if (ParseVersion(Version) is null) return "Số phiên bản trong tệp cập nhật không đúng.";
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return "Địa chỉ tải bản cập nhật không an toàn.";
        if (Sha256.Length != 64 || !Sha256.All(Uri.IsHexDigit)) return "Mã kiểm tra tệp cập nhật không đúng.";
        if (Size <= 0 || Size > MaxSize) return "Kích thước bản cập nhật không đúng.";
        try
        {
            var verifier = new Ed25519Signer();
            verifier.Init(false, new Ed25519PublicKeyParameters(Convert.FromBase64String(publicKeyBase64), 0));
            var msg = Encoding.UTF8.GetBytes($"{Product}|{Version}|{Sha256}|{Url}");
            verifier.BlockUpdate(msg, 0, msg.Length);
            return verifier.VerifySignature(Convert.FromBase64String(Sig)) ? null : "Chữ ký bản cập nhật không đúng. Không cài bản này.";
        }
        catch (FormatException) { return "Chữ ký bản cập nhật không đúng. Không cài bản này."; }
        catch (ArgumentException) { return "Chữ ký bản cập nhật không đúng. Không cài bản này."; }
    }

    public bool IsNewerThan(string current) =>
        ParseVersion(Version) is { } a && ParseVersion(current) is { } b && a > b;

    /// <summary>"1.2.10" → Version(1,2,10); so sánh đúng 1.2.10 &gt; 1.2.9.</summary>
    public static Version? ParseVersion(string? text)
    {
        var parts = (text ?? "").Trim().Split('.');
        if (parts.Length is < 2 or > 4) return null;
        var n = new int[4];
        for (var i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i])) return null;
        return new Version(n[0], n[1], n[2], n[3]);
    }

    /// <summary>Kiểm tra tệp đã tải đúng kích thước và SHA-256 ghi trong tệp cập nhật.</summary>
    public string? CheckFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != Size) return "Tệp tải về không đủ dung lượng, thử tải lại.";
        using var stream = File.OpenRead(path);
        var hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        return hash == Sha256 ? null : "Tệp tải về bị lỗi hoặc đã bị thay đổi. Không cài tệp này.";
    }
}
