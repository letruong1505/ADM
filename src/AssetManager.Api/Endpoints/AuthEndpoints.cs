using AssetManager.Api.Auth;
using AssetManager.Data.Repositories;
using AssetManager.Data.Auditing;
using AssetManager.Domain;
using AssetManager.Domain.Security;

namespace AssetManager.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", async (LoginRequest req, IUserRepository users, ISessionRepository sessions, IUnitOfWork uow) =>
        {
            var now = DateTimeOffset.UtcNow;
            var user = await users.GetByUsernameAsync(req.Username);
            if (user is null)
                return Responses.Error(401, "Sai tên đăng nhập hoặc mật khẩu.");
            if (!user.IsActive)
                return Responses.Error(403, "Tài khoản đã bị khóa. Liên hệ quản trị viên.");
            if (user.IsLockedAt(now))
                return Responses.Error(423, "Tài khoản đang tạm khóa do nhập sai nhiều lần. Thử lại sau.");

            if (!PasswordHasher.Verify(req.Password, user.PasswordHash))
            {
                user.RecordFailedLogin(now);
                await uow.SaveChangesAsync();
                return Responses.Error(401, "Sai tên đăng nhập hoặc mật khẩu.");
            }

            user.RecordSuccessfulLogin();
            var token = SessionToken.Generate();
            sessions.Add(new UserSession(user.Id, SessionToken.Hash(token), now));
            await uow.SaveChangesAsync();

            return Results.Ok(new { token, mustChangePassword = user.MustChangePassword, user = Views.UserView(user) });
        });

        group.MapPost("/logout", async (HttpContext ctx, ISessionRepository sessions, IUnitOfWork uow) =>
        {
            var token = Responses.ExtractToken(ctx);
            if (token is not null)
            {
                var session = await sessions.GetByTokenHashAsync(SessionToken.Hash(token));
                session?.Revoke(DateTimeOffset.UtcNow);
                await uow.SaveChangesAsync();
            }
            return Results.NoContent();
        }).RequireAuthorization(Policies.PasswordChangeAllowed);

        group.MapGet("/me", async (ICurrentUser me, IUserRepository users) =>
        {
            var user = await Responses.CurrentUserAsync(me, users);
            return user is null
                ? Responses.Error(401, "Phiên không hợp lệ.")
                : Results.Ok(Views.UserView(user));
        }).RequireAuthorization(Policies.PasswordChangeAllowed);

        group.MapPost("/change-password", async (ChangePasswordRequest req, ICurrentUser me, IUserRepository users, IUnitOfWork uow) =>
        {
            var user = await Responses.CurrentUserAsync(me, users);
            if (user is null)
                return Responses.Error(401, "Phiên không hợp lệ.");
            if (!PasswordHasher.Verify(req.CurrentPassword, user.PasswordHash))
                return Responses.Error(422, "Mật khẩu hiện tại không đúng.");
            if (req.NewPassword == req.CurrentPassword)
                return Responses.Error(422, "Mật khẩu mới phải khác mật khẩu hiện tại.");
            if (Responses.CheckPassword(req.NewPassword) is { } weak)
                return weak;

            user.ChangePassword(PasswordHasher.Hash(req.NewPassword));
            // Tài khoản mặc định admin chưa có mã khôi phục: cấp ngay sau lần đổi mật khẩu đầu tiên, hiện một lần.
            string? recoveryKey = null;
            if (user.Role == UserRole.Accountant && string.IsNullOrEmpty(user.RecoveryKeyHash))
            {
                recoveryKey = RecoveryKey.Generate();
                user.SetRecoveryKey(RecoveryKey.Hash(recoveryKey));
            }
            await uow.SaveChangesAsync();
            return Results.Ok(new { recoveryKey });
        }).RequireAuthorization(Policies.PasswordChangeAllowed);

        // Khôi phục tài khoản kế toán bằng mã khôi phục. Mã cũ mất hiệu lực, mã mới được cấp một lần.
        group.MapPost("/recover-admin", async (RecoverAdminRequest req, IUserRepository users, ISessionRepository sessions, INotificationRepository notifications, IUnitOfWork uow) =>
        {
            var now = DateTimeOffset.UtcNow;
            var user = await users.GetByUsernameAsync(req.Username);
            if (user is null || user.Role != UserRole.Accountant || string.IsNullOrEmpty(user.RecoveryKeyHash))
                return Responses.Error(401, "Thông tin khôi phục không hợp lệ.");
            if (!user.IsActive)
                return Responses.Error(403, "Tài khoản đã bị khóa.");
            if (user.IsLockedAt(now))
                return Responses.Error(423, "Tài khoản đang tạm khóa do nhập sai nhiều lần. Thử lại sau.");

            if (!RecoveryKey.Verify(req.RecoveryKey, user.RecoveryKeyHash))
            {
                user.RecordFailedLogin(now);
                await uow.SaveChangesAsync();
                return Responses.Error(401, "Thông tin khôi phục không hợp lệ.");
            }
            if (Responses.CheckPassword(req.NewPassword) is { } weak)
                return weak;

            var newKey = RecoveryKey.Generate();
            user.ResetWithRecoveryKey(PasswordHasher.Hash(req.NewPassword), RecoveryKey.Hash(newKey));
            await sessions.RevokeAllForUserAsync(user.Id);

            // Mục 5.2: mỗi lần khôi phục đều thông báo cho các kế toán khác.
            var message = $"Tài khoản kế toán {user.Username} vừa được khôi phục bằng mã khôi phục lúc {now:yyyy-MM-dd HH:mm} UTC. Nếu không phải bạn thực hiện, hãy kiểm tra nhật ký ngay.";
            foreach (var recipient in await users.ListActiveAccountantIdsAsync())
            {
                if (recipient != user.Id)
                    notifications.Add(new Notification(recipient, message, now));
            }
            await uow.SaveChangesAsync();

            return Results.Ok(new { recoveryKey = newKey });
        });
    }
}
