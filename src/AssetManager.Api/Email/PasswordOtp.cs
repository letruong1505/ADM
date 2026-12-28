using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using AssetManager.Data;
using AssetManager.Domain;
using AssetManager.Domain.Security;

namespace AssetManager.Api.Email;

/// <summary>
/// Mã OTP 6 số để đặt lại mật khẩu qua email. Chỉ lưu bản băm (PBKDF2) trong bảng Settings, khóa otp.{userId}.
/// Hiệu lực 10 phút, sai 5 lần là hủy, gửi lại sau ít nhất 60 giây, tối đa 5 mã mỗi giờ cho một tài khoản.
/// </summary>
public static class PasswordOtp
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendDelay = TimeSpan.FromSeconds(60);
    public const int MaxAttempts = 5;
    public const int MaxPerHour = 5;

    private sealed record State(string Hash, long ExpiresUnix, int Attempts, long LastSentUnix, int SentInWindow, long WindowStartUnix);

    private static string Key(Guid userId) => "otp." + userId.ToString("N");

    public static string Generate() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>Kiểm tra được gửi mã mới không; null là được, nếu không trả về lý do.</summary>
    public static async Task<string?> CanSendAsync(AppDbContext db, Guid userId, DateTimeOffset now)
    {
        var s = await LoadAsync(db, userId);
        if (s is null) return null;
        if (now.ToUnixTimeSeconds() - s.LastSentUnix < (long)ResendDelay.TotalSeconds)
            return "Vừa gửi mã. Chờ 1 phút rồi bấm gửi lại.";
        var inWindow = now.ToUnixTimeSeconds() - s.WindowStartUnix < 3600 ? s.SentInWindow : 0;
        return inWindow >= MaxPerHour ? "Đã gửi quá 5 mã trong 1 giờ. Thử lại sau." : null;
    }

    /// <summary>Lưu mã mới (bản băm), mã cũ mất hiệu lực.</summary>
    public static async Task StoreAsync(AppDbContext db, Guid userId, string code, DateTimeOffset now)
    {
        var old = await LoadAsync(db, userId);
        var nowUnix = now.ToUnixTimeSeconds();
        var fresh = old is null || nowUnix - old.WindowStartUnix >= 3600;
        var state = new State(PasswordHasher.Hash(code), (now + Lifetime).ToUnixTimeSeconds(), 0, nowUnix,
            fresh ? 1 : old!.SentInWindow + 1, fresh ? nowUnix : old!.WindowStartUnix);
        await SaveAsync(db, userId, state);
    }

    /// <summary>Kiểm tra mã. Đúng thì hủy mã (dùng một lần). Sai thì tăng số lần sai, quá 5 lần thì hủy.</summary>
    public static async Task<string?> VerifyAsync(AppDbContext db, Guid userId, string code, DateTimeOffset now)
    {
        var s = await LoadAsync(db, userId);
        if (s is null || s.Hash.Length == 0) return "Mã OTP không đúng hoặc đã hết hạn. Bấm gửi mã mới.";
        if (now.ToUnixTimeSeconds() > s.ExpiresUnix)
        {
            await SaveAsync(db, userId, s with { Hash = string.Empty });
            return "Mã OTP đã hết hạn (10 phút). Bấm gửi mã mới.";
        }
        var clean = new string((code ?? string.Empty).Where(char.IsDigit).ToArray());
        if (clean.Length == 6 && PasswordHasher.Verify(clean, s.Hash))
        {
            await SaveAsync(db, userId, s with { Hash = string.Empty });
            return null;
        }
        var attempts = s.Attempts + 1;
        await SaveAsync(db, userId, attempts >= MaxAttempts ? s with { Hash = string.Empty, Attempts = attempts } : s with { Attempts = attempts });
        return attempts >= MaxAttempts
            ? "Nhập sai mã quá 5 lần, mã đã bị hủy. Bấm gửi mã mới."
            : $"Mã OTP không đúng. Còn {MaxAttempts - attempts} lần thử.";
    }

    /// <summary>Che bớt email khi báo đã gửi, ví dụ k***n@gmail.com.</summary>
    public static string Mask(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0) return "***";
        var name = email[..at];
        var shown = name.Length <= 2 ? name[..1] + "***" : name[..1] + "***" + name[^1];
        return shown + email[at..];
    }

    private static async Task<State?> LoadAsync(AppDbContext db, Guid userId)
    {
        var row = await db.Settings.FindAsync(Key(userId));
        if (row is null || row.Value.Length == 0) return null;
        try { return JsonSerializer.Deserialize<State>(row.Value); }
        catch (JsonException) { return null; }
    }

    private static async Task SaveAsync(AppDbContext db, Guid userId, State state)
    {
        var json = JsonSerializer.Serialize(state);
        var row = await db.Settings.FindAsync(Key(userId));
        if (row is null) db.Settings.Add(new AppSetting(Key(userId), json));
        else row.Value = json;
        await db.SaveChangesAsync();
    }
}
