using System.Globalization;
using AssetManager.Data;
using AssetManager.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Email;

/// <summary>
/// Hộp thư dùng để gửi mã OTP (ví dụ Gmail với mật khẩu ứng dụng). Lưu trong bảng Settings với khóa smtp.*;
/// mật khẩu được mã hóa bằng Data Protection (khóa nằm trên máy chủ), không trả về cho phần mềm.
/// </summary>
public sealed record EmailSettings(string Host, int Port, string Security, string Username, string Password, string FromAddress, string FromName)
{
    public static readonly string[] SecurityModes = { "auto", "starttls", "ssl", "none" };
    private const string Purpose = "AssetManager.SmtpPassword.v1";

    public bool IsConfigured => Host.Length > 0 && FromAddress.Length > 0;

    public static async Task<EmailSettings> LoadAsync(AppDbContext db, IDataProtectionProvider protection)
    {
        var map = await db.Settings.Where(s => s.Key.StartsWith("smtp.")).ToDictionaryAsync(s => s.Key, s => s.Value);
        string Get(string k) => map.TryGetValue("smtp." + k, out var v) ? v : string.Empty;
        var password = string.Empty;
        if (Get("password") is { Length: > 0 } enc)
        {
            try { password = protection.CreateProtector(Purpose).Unprotect(enc); }
            catch (System.Security.Cryptography.CryptographicException) { password = string.Empty; }
        }
        return new EmailSettings(Get("host"), int.TryParse(Get("port"), NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? p : 587,
            Get("security") is { Length: > 0 } sec ? sec : "auto", Get("username"), password, Get("from"), Get("fromName"));
    }

    /// <summary>Có mật khẩu đã lưu nhưng không giải mã được (ví dụ cài lại máy chủ): cần nhập lại.</summary>
    public static async Task<bool> PasswordUnreadableAsync(AppDbContext db, IDataProtectionProvider protection)
    {
        var row = await db.Settings.FindAsync("smtp.password");
        if (row is null || row.Value.Length == 0) return false;
        try { protection.CreateProtector(Purpose).Unprotect(row.Value); return false; }
        catch (System.Security.Cryptography.CryptographicException) { return true; }
    }

    /// <summary>Lưu cài đặt. newPassword null: giữ mật khẩu cũ; chuỗi rỗng: xóa.</summary>
    public static async Task SaveAsync(AppDbContext db, IDataProtectionProvider protection, EmailSettings s, string? newPassword)
    {
        await Set(db, "smtp.host", s.Host);
        await Set(db, "smtp.port", s.Port.ToString(CultureInfo.InvariantCulture));
        await Set(db, "smtp.security", s.Security);
        await Set(db, "smtp.username", s.Username);
        await Set(db, "smtp.from", s.FromAddress);
        await Set(db, "smtp.fromName", s.FromName);
        if (newPassword is not null)
            await Set(db, "smtp.password", newPassword.Length == 0 ? string.Empty : protection.CreateProtector(Purpose).Protect(newPassword));
        await db.SaveChangesAsync();
    }

    private static async Task Set(AppDbContext db, string key, string value)
    {
        var row = await db.Settings.FindAsync(key);
        if (row is null) db.Settings.Add(new AppSetting(key, value));
        else row.Value = value;
    }
}

/// <summary>Gửi một email văn bản. Tách ra để kiểm thử thay bằng bản giả.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailSettings settings, string to, string subject, string body, CancellationToken ct = default);
}

/// <summary>Gửi qua SMTP bằng MailKit (Gmail, Outlook, hosting của công ty…).</summary>
public sealed class SmtpEmailSender : IEmailSender
{
    public async Task SendAsync(EmailSettings settings, string to, string subject, string body, CancellationToken ct = default)
    {
        var message = new MimeKit.MimeMessage();
        message.From.Add(new MimeKit.MailboxAddress(string.IsNullOrWhiteSpace(settings.FromName) ? "Quản lý tài sản" : settings.FromName, settings.FromAddress));
        message.To.Add(MimeKit.MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new MimeKit.TextPart("plain") { Text = body };

        var options = settings.Security switch
        {
            "starttls" => MailKit.Security.SecureSocketOptions.StartTls,
            "ssl" => MailKit.Security.SecureSocketOptions.SslOnConnect,
            "none" => MailKit.Security.SecureSocketOptions.None,
            _ => MailKit.Security.SecureSocketOptions.Auto
        };
        using var client = new MailKit.Net.Smtp.SmtpClient { Timeout = 20000 };
        await client.ConnectAsync(settings.Host, settings.Port, options, ct);
        if (settings.Username.Length > 0)
            await client.AuthenticateAsync(settings.Username, settings.Password, ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
    }
}
