using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AssetManager.Client.Services;

/// <summary>
/// Địa chỉ máy chủ (IP hoặc tên máy) và cổng mà người dùng nhập ở màn hình đăng nhập.
/// Lưu theo từng người dùng Windows tại %LocalAppData%\AssetManager\ket-noi.json, không cần quyền quản trị.
/// </summary>
public sealed record ConnectionSettings(string Host, int Port)
{
    public const int DefaultPort = 5000;
    public static readonly ConnectionSettings Default = new("localhost", DefaultPort);

    private static readonly Regex HostPattern = new(@"^[A-Za-z0-9]([A-Za-z0-9\-\.]{0,251}[A-Za-z0-9])?$", RegexOptions.Compiled);

    public string BaseUrl => $"http://{Host}:{Port}";

    /// <summary>Kiểm tra ô nhập; trả về thông báo lỗi tiếng Việt hoặc null nếu hợp lệ.</summary>
    public static string? Validate(string host, string port, out ConnectionSettings? result)
    {
        result = null;
        host = (host ?? string.Empty).Trim();
        if (host.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) host = host[7..];
        host = host.TrimEnd('/');
        if (host.Length == 0) return "Nhập địa chỉ IP hoặc tên máy chủ, ví dụ 192.168.1.10.";
        if (!HostPattern.IsMatch(host)) return "Địa chỉ máy chủ chỉ gồm số, chữ, dấu chấm và gạch ngang, ví dụ 192.168.1.10.";
        if (LooksLikeIpv4(host) && !IsValidIpv4(host)) return "Địa chỉ IP chưa đúng: mỗi phần từ 0 đến 255, ví dụ 192.168.1.10.";
        if (!int.TryParse((port ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var p) || p < 1 || p > 65535)
            return "Cổng là số từ 1 đến 65535, mặc định 5000.";
        result = new ConnectionSettings(host, p);
        return null;
    }

    private static bool LooksLikeIpv4(string host) => host.All(c => char.IsDigit(c) || c == '.');

    private static bool IsValidIpv4(string host)
    {
        var parts = host.Split('.');
        return parts.Length == 4 && parts.All(x => x.Length is > 0 and <= 3 && int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= 255);
    }

    /// <summary>Đọc từ địa chỉ dạng http://host:port (appsettings.json cũ).</summary>
    public static ConnectionSettings? FromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != "http")
            return null;
        return new ConnectionSettings(uri.Host, uri.IsDefaultPort ? DefaultPort : uri.Port);
    }

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AssetManager", "ket-noi.json");

    /// <summary>Lần đã kết nối được gần nhất; nếu chưa có thì lấy ServerAddress trong appsettings.json cạnh file exe.</summary>
    public static ConnectionSettings Load(string? savedPath = null, string? appSettingsPath = null)
    {
        savedPath ??= FilePath;
        appSettingsPath ??= Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        try
        {
            if (File.Exists(savedPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(savedPath));
                var r = doc.RootElement;
                if (r.TryGetProperty("host", out var h) && r.TryGetProperty("port", out var p) &&
                    Validate(h.GetString() ?? "", p.GetRawText(), out var saved) is null && saved is not null)
                    return saved;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { }
        try
        {
            if (File.Exists(appSettingsPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(appSettingsPath));
                if (doc.RootElement.TryGetProperty("ServerAddress", out var v) && FromUrl(v.GetString()) is { } fromFile)
                    return fromFile;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { }
        return Default;
    }

    public void Save(string? savedPath = null)
    {
        savedPath ??= FilePath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(savedPath)!);
            File.WriteAllText(savedPath, JsonSerializer.Serialize(new { host = Host, port = Port }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
