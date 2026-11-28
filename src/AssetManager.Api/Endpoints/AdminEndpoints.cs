using AssetManager.Api.Auth;
using AssetManager.Data.Repositories;
using AssetManager.Domain;
using AssetManager.Domain.Security;

namespace AssetManager.Api.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization(Policies.Admin);

        admin.MapGet("/users", async (IUserRepository users) =>
            Results.Ok((await users.ListAsync()).Select(Views.UserView)));

        admin.MapPost("/users", async (CreateUserRequest req, IUserRepository users, IBranchRepository branches, IUnitOfWork uow) =>
        {
            if (await users.GetByUsernameAsync(req.Username) is not null)
                return Responses.Error(409, "Tên đăng nhập đã tồn tại.");
            if (Responses.CheckPassword(req.TemporaryPassword) is { } weak)
                return weak;

            var branchIds = req.BranchIds ?? new List<Guid>();
            foreach (var id in branchIds)
                if (await branches.GetByIdAsync(id) is null)
                    return Responses.Error(422, $"Chi nhánh {id} không tồn tại.");

            // Mã khôi phục chỉ có ở tài khoản quản trị viên (mục 5.2).
            var recoveryKey = req.Role == UserRole.Admin ? RecoveryKey.Generate() : null;
            var temporaryHash = PasswordHasher.Hash(req.TemporaryPassword);
            var user = new UserAccount(
                req.Username, req.FullName, req.Email, req.Role, temporaryHash,
                recoveryKey is null ? string.Empty : RecoveryKey.Hash(recoveryKey));
            user.GrantAccess(req.Role, req.AllBranches, branchIds);
            user.SetTemporaryPassword(temporaryHash);

            users.Add(user);
            await uow.SaveChangesAsync();
            return Results.Ok(new { user = Views.UserView(user), recoveryKey });
        });

        admin.MapPut("/users/{id:guid}/access", async (Guid id, UpdateAccessRequest req, IUserRepository users, IBranchRepository branches, IUnitOfWork uow) =>
        {
            var user = await users.GetByIdAsync(id);
            if (user is null)
                return Responses.Error(404, "Không tìm thấy tài khoản.");

            if (user.Role == UserRole.Admin && user.IsActive && req.Role != UserRole.Admin
                && await users.CountActiveAdminsAsync() <= 1)
                return Responses.Error(422, "Không thể gỡ quyền quản trị viên cuối cùng đang hoạt động.");

            var branchIds = req.BranchIds ?? new List<Guid>();
            foreach (var branchId in branchIds)
                if (await branches.GetByIdAsync(branchId) is null)
                    return Responses.Error(422, $"Chi nhánh {branchId} không tồn tại.");

            user.GrantAccess(req.Role, req.AllBranches, branchIds);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.UserView(user));
        });

        admin.MapPost("/users/{id:guid}/deactivate", async (Guid id, IUserRepository users, ISessionRepository sessions, IUnitOfWork uow) =>
        {
            var user = await users.GetByIdAsync(id);
            if (user is null)
                return Responses.Error(404, "Không tìm thấy tài khoản.");
            if (user.Role == UserRole.Admin && user.IsActive && await users.CountActiveAdminsAsync() <= 1)
                return Responses.Error(422, "Không thể khóa quản trị viên cuối cùng đang hoạt động.");

            user.Deactivate();
            await sessions.RevokeAllForUserAsync(id);
            await uow.SaveChangesAsync();
            return Results.NoContent();
        });

        admin.MapPost("/users/{id:guid}/activate", async (Guid id, IUserRepository users, IUnitOfWork uow) =>
        {
            var user = await users.GetByIdAsync(id);
            if (user is null)
                return Responses.Error(404, "Không tìm thấy tài khoản.");
            user.Activate();
            await uow.SaveChangesAsync();
            return Results.NoContent();
        });

        // Đặt mật khẩu tạm thời: người dùng phải đổi ngay ở lần đăng nhập kế tiếp.
        admin.MapPost("/users/{id:guid}/reset-password", async (Guid id, TemporaryPasswordRequest req, IUserRepository users, ISessionRepository sessions, IUnitOfWork uow) =>
        {
            var user = await users.GetByIdAsync(id);
            if (user is null)
                return Responses.Error(404, "Không tìm thấy tài khoản.");
            if (Responses.CheckPassword(req.TemporaryPassword) is { } weak)
                return weak;

            user.SetTemporaryPassword(PasswordHasher.Hash(req.TemporaryPassword));
            await sessions.RevokeAllForUserAsync(id);
            await uow.SaveChangesAsync();
            return Results.NoContent();
        });

        admin.MapPost("/branches", async (CreateBranchRequest req, IBranchRepository branches, IUnitOfWork uow) =>
        {
            if (await branches.CodeExistsAsync(req.Code))
                return Responses.Error(409, "Mã chi nhánh đã tồn tại.");
            var branch = new Branch(req.Code, req.Name);
            branches.Add(branch);
            await uow.SaveChangesAsync();
            return Results.Ok(new { branch.Id, branch.Code, branch.Name });
        });

        admin.MapPost("/branches/{id:guid}/departments", async (Guid id, CreateDepartmentRequest req, IBranchRepository branches, IUnitOfWork uow) =>
        {
            if (await branches.GetByIdAsync(id) is null)
                return Responses.Error(404, "Không tìm thấy chi nhánh.");
            var department = new Department(id, req.Name);
            branches.AddDepartment(department);
            await uow.SaveChangesAsync();
            return Results.Ok(new { department.Id, department.BranchId, department.Name });
        });

        admin.MapGet("/audit", async (int? take, IAuditRepository audit) =>
            Results.Ok((await audit.ListRecentAsync(Math.Clamp(take ?? 200, 1, 1000)))
                .Select(a => new { a.OccurredAtUtc, a.UserId, a.Action, a.EntityType, a.EntityId, a.Changes })));
    }
}
