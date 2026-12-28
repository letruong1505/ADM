using AssetManager.Api.Auth;
using AssetManager.Data.Repositories;
using AssetManager.Domain;
using AssetManager.Domain.Security;

namespace AssetManager.Api.Endpoints;

public static class SetupEndpoints
{
    /// <summary>Thiết lập lần đầu: chỉ hoạt động khi chưa có tài khoản nào.</summary>
    public static void MapSetupEndpoints(this WebApplication app)
    {
        app.MapGet("/api/setup/status", async (IUserRepository users) =>
            Results.Ok(new { initialized = await users.AnyAsync(), version = Licensing.LicenseEndpoints.Version }));

        app.MapPost("/api/setup", async (SetupRequest req, IUserRepository users, IUnitOfWork uow) =>
        {
            if (await users.AnyAsync())
                return Responses.Error(409, "Hệ thống đã được thiết lập. Màn hình này đã bị khóa.");
            if (string.IsNullOrWhiteSpace(req.Email))
                return Responses.Error(422, "Kế toán phải có email.");
            if (Responses.CheckPassword(req.Password) is { } weak)
                return weak;

            var recoveryKey = RecoveryKey.Generate();
            var admin = new UserAccount(
                req.Username, req.FullName, req.Email, UserRole.Accountant,
                PasswordHasher.Hash(req.Password), RecoveryKey.Hash(recoveryKey));
            admin.GrantAccess(UserRole.Accountant, allBranches: true, Array.Empty<Guid>());

            users.Add(admin);
            await uow.SaveChangesAsync();

            // Mã khôi phục chỉ được hiển thị một lần; server chỉ giữ bản băm.
            return Results.Ok(new { recoveryKey, user = Views.UserView(admin) });
        });
    }
}
