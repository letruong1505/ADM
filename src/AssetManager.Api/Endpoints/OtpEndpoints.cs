using AssetManager.Api.Auth;
using AssetManager.Api.Email;
using AssetManager.Data;
using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;
using AssetManager.Domain;
using AssetManager.Domain.Security;
using Microsoft.AspNetCore.DataProtection;

namespace AssetManager.Api.Endpoints;

public sealed record OtpRequest(string Username);
public sealed record OtpResetRequest(string Username, string Code, string NewPassword);
public sealed record EmailSettingsRequest(string Host, int Port, string Security, string? Username, string? Password, string FromAddress, string? FromName);
public sealed record EmailTestRequest(string? To);
public sealed record ChangeEmailRequest(string? Email);

/// <summary>
/// Quên mật khẩu: kế toán trưởng thêm email cho từng tài khoản và cài hộp thư gửi mã; người dùng nhận mã OTP 6 số qua email
/// để tự đặt lại mật khẩu. Mã khôi phục (cho kế toán) vẫn dùng được song song.
/// </summary>
public static class OtpEndpoints
{
    public static void MapOtpEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth/otp");

        auth.MapPost("/request", async (OtpRequest req, IUserRepository users, AppDbContext db, IDataProtectionProvider protection,
            IEmailSender sender, TimeProvider clock, ILoggerFactory logs) =>
        {
            var settings = await EmailSettings.LoadAsync(db, protection);
            if (!settings.IsConfigured)
                return Responses.Error(503, "Phần mềm chưa cài email gửi mã OTP. Nhờ kế toán trưởng cài ở tab Bản quyền và cài đặt, mục Email gửi mã OTP.");

            var user = await users.GetByUsernameAsync(req.Username ?? string.Empty);
            // Không phân biệt "không có tài khoản" và "tài khoản chưa có email" để tránh dò tên đăng nhập.
            if (user is null || string.IsNullOrEmpty(user.Email))
                return Responses.Error(422, "Tài khoản này chưa có email nhận mã. Nhờ kế toán trưởng thêm email ở tab Tài khoản, hoặc đặt mật khẩu tạm cho bạn.");
            if (!user.IsActive)
                return Responses.Error(403, "Tài khoản đã bị khóa. Liên hệ kế toán trưởng.");

            var now = clock.GetUtcNow();
            if (await PasswordOtp.CanSendAsync(db, user.Id, now) is { } wait)
                return Responses.Error(429, wait);

            var code = PasswordOtp.Generate();
            try
            {
                await sender.SendAsync(settings, user.Email, "Mã OTP đặt lại mật khẩu - Quản lý tài sản",
                    $"Xin chào {user.FullName},\n\n" +
                    $"Mã OTP để đặt lại mật khẩu tài khoản {user.Username}: {code}\n" +
                    "Mã có hiệu lực 10 phút và chỉ dùng một lần.\n\n" +
                    "Nếu bạn không yêu cầu đặt lại mật khẩu, hãy bỏ qua email này và báo kế toán trưởng.\n\n" +
                    "Phần mềm Quản lý tài sản");
            }
            catch (Exception ex)
            {
                logs.CreateLogger("Otp").LogWarning(ex, "Gửi email OTP thất bại");
                return Responses.Error(502, "Không gửi được email. Nhờ kế toán trưởng bấm \"Gửi thử\" ở mục Email gửi mã OTP để kiểm tra cài đặt.");
            }
            await PasswordOtp.StoreAsync(db, user.Id, code, now);
            return Results.Ok(new { sentTo = PasswordOtp.Mask(user.Email), minutes = (int)PasswordOtp.Lifetime.TotalMinutes });
        });

        auth.MapPost("/reset", async (OtpResetRequest req, IUserRepository users, ISessionRepository sessions, INotificationRepository notifications,
            IUnitOfWork uow, AppDbContext db, TimeProvider clock) =>
        {
            var user = await users.GetByUsernameAsync(req.Username ?? string.Empty);
            if (user is null || string.IsNullOrEmpty(user.Email))
                return Responses.Error(422, "Mã OTP không đúng hoặc đã hết hạn. Bấm gửi mã mới.");
            if (!user.IsActive)
                return Responses.Error(403, "Tài khoản đã bị khóa. Liên hệ kế toán trưởng.");
            if (Responses.CheckPassword(req.NewPassword ?? string.Empty) is { } weak)
                return weak;

            var now = clock.GetUtcNow();
            if (await PasswordOtp.VerifyAsync(db, user.Id, req.Code ?? string.Empty, now) is { } bad)
                return Responses.Error(422, bad);

            user.ChangePassword(PasswordHasher.Hash(req.NewPassword!));
            await sessions.RevokeAllForUserAsync(user.Id);
            var message = $"Tài khoản {user.Username} vừa đặt lại mật khẩu bằng mã OTP qua email lúc {now.ToLocalTime():dd/MM/yyyy HH:mm}. Nếu không phải người đó thực hiện, hãy khóa tài khoản và kiểm tra ngay.";
            foreach (var recipient in await users.ListActiveAccountantIdsAsync())
                if (recipient != user.Id)
                    notifications.Add(new Notification(recipient, message, now));
            await uow.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });

        var admin = app.MapGroup("/api/admin").RequireAuthorization(Policies.Admin);

        admin.MapGet("/settings/email", async (AppDbContext db, IDataProtectionProvider protection) =>
        {
            var s = await EmailSettings.LoadAsync(db, protection);
            return Results.Ok(new
            {
                host = s.Host, port = s.Port, security = s.Security, username = s.Username, fromAddress = s.FromAddress, fromName = s.FromName,
                hasPassword = s.Password.Length > 0, passwordUnreadable = await EmailSettings.PasswordUnreadableAsync(db, protection)
            });
        });

        admin.MapPut("/settings/email", async (EmailSettingsRequest req, AppDbContext db, IDataProtectionProvider protection) =>
        {
            var host = (req.Host ?? string.Empty).Trim();
            var from = (req.FromAddress ?? string.Empty).Trim();
            var security = (req.Security ?? "auto").Trim().ToLowerInvariant();
            if (host.Length == 0) return Responses.Error(422, "Nhập máy chủ gửi thư (SMTP), ví dụ smtp.gmail.com.");
            if (req.Port is < 1 or > 65535) return Responses.Error(422, "Cổng SMTP là số từ 1 đến 65535, thường là 587.");
            if (!EmailSettings.SecurityModes.Contains(security)) return Responses.Error(422, "Kiểu bảo mật không hợp lệ.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(from, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                return Responses.Error(422, "Email gửi đi không đúng định dạng.");
            var s = new EmailSettings(host, req.Port, security, (req.Username ?? string.Empty).Trim(), string.Empty, from, (req.FromName ?? string.Empty).Trim());
            await EmailSettings.SaveAsync(db, protection, s, req.Password);
            return Results.NoContent();
        });

        admin.MapPost("/settings/email/test", async (EmailTestRequest req, ICurrentUser me, IUserRepository users, AppDbContext db,
            IDataProtectionProvider protection, IEmailSender sender) =>
        {
            var s = await EmailSettings.LoadAsync(db, protection);
            if (!s.IsConfigured) return Responses.Error(422, "Lưu cài đặt email trước khi gửi thử.");
            var to = string.IsNullOrWhiteSpace(req.To) ? (await Responses.CurrentUserAsync(me, users))?.Email : req.To.Trim();
            if (string.IsNullOrWhiteSpace(to)) return Responses.Error(422, "Tài khoản của bạn chưa có email. Nhập email nhận thư thử.");
            try
            {
                await sender.SendAsync(s, to, "Thư thử - Quản lý tài sản",
                    "Cài đặt email gửi mã OTP của phần mềm Quản lý tài sản hoạt động tốt.\n\nPhần mềm Quản lý tài sản");
            }
            catch (Exception ex)
            {
                // Chỉ kế toán trưởng thấy chi tiết lỗi, để sửa cài đặt.
                return Responses.Error(502, "Không gửi được: " + ex.Message);
            }
            return Results.Ok(new { sentTo = to });
        });

        admin.MapPut("/users/{id:guid}/email", async (Guid id, ChangeEmailRequest req, IUserRepository users, IUnitOfWork uow) =>
        {
            var user = await users.GetByIdAsync(id);
            if (user is null) return Responses.Error(404, "Không tìm thấy tài khoản.");
            user.ChangeEmail(req.Email);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.UserView(user));
        });
    }
}
