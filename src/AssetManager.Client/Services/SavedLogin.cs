using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AssetManager.Client.Services;

/// <summary>
/// "Ghi nhớ mật khẩu" ở màn hình đăng nhập. Chỉ lưu khi người dùng tích ô ghi nhớ.
/// Mật khẩu được mã hóa bằng DPAPI của Windows theo tài khoản Windows đang dùng: tài khoản Windows khác hoặc máy khác
/// không giải mã được. Lưu tại %LocalAppData%\AssetManager\dang-nhap.json, mỗi máy chủ (IP:cổng) một mục.
/// </summary>
public static class SavedLogin
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AssetManager.SavedLogin.v1");

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AssetManager", "dang-nhap.json");

    public sealed record Entry(string Username, string Password);

    /// <summary>Tên đăng nhập và mật khẩu đã ghi nhớ cho máy chủ này, hoặc null.</summary>
    public static Entry? Load(string server)
    {
        try
        {
            var all = ReadAll();
            if (!all.TryGetValue(server, out var item)) return null;
            var password = string.Empty;
            if (!string.IsNullOrEmpty(item.Secret))
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(item.Secret), Entropy, DataProtectionScope.CurrentUser);
                password = Encoding.UTF8.GetString(bytes);
            }
            return new Entry(item.Username ?? string.Empty, password);
        }
        catch (Exception ex) when (ex is IOException or JsonException or CryptographicException or FormatException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Ghi nhớ tên đăng nhập; mật khẩu chỉ lưu khi có (null hoặc rỗng thì chỉ nhớ tên).</summary>
    public static void Save(string server, string username, string? password)
    {
        try
        {
            var all = ReadAll();
            var secret = string.IsNullOrEmpty(password)
                ? null
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), Entropy, DataProtectionScope.CurrentUser));
            all[server] = new Stored { Username = username, Secret = secret };
            WriteAll(all);
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException) { }
    }

    /// <summary>Đổi mật khẩu đã ghi nhớ (sau khi người dùng đổi mật khẩu), giữ nguyên tên đăng nhập.</summary>
    public static void UpdatePassword(string server, string username, string newPassword) => Save(server, username, newPassword);

    /// <summary>Bỏ ghi nhớ mật khẩu cho máy chủ này (vẫn nhớ tên đăng nhập cho tiện).</summary>
    public static void Forget(string server, string username)
    {
        try
        {
            var all = ReadAll();
            all[server] = new Stored { Username = username, Secret = null };
            WriteAll(all);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private sealed class Stored
    {
        public string? Username { get; set; }
        public string? Secret { get; set; }
    }

    private static Dictionary<string, Stored> ReadAll()
    {
        if (!File.Exists(FilePath)) return new Dictionary<string, Stored>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, Stored>>(File.ReadAllText(FilePath));
            return data is null
                ? new Dictionary<string, Stored>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, Stored>(data, StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, Stored>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void WriteAll(Dictionary<string, Stored> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(all));
    }
}
