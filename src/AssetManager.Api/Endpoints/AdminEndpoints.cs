using AssetManager.Api.Auth;
using AssetManager.Data.Repositories;
using AssetManager.Domain;
using AssetManager.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization(Policies.Admin);

        admin.MapGet("/users", async (IUserRepository users) =>
            Results.Ok((await users.ListAsync()).Select(Views.UserView)));

        admin.MapPost("/users", async (CreateUserRequest req, IUserRepository users, IBranchRepository branches, IUnitOfWork uow, AssetManager.Data.AppDbContext db) =>
        {
            if (await users.GetByUsernameAsync(req.Username) is not null)
                return Responses.Error(409, "Tên đăng nhập đã tồn tại.");
            if (Responses.CheckPassword(req.TemporaryPassword) is { } weak)
                return weak;

            var branchIds = req.BranchIds ?? new List<Guid>();
            foreach (var id in branchIds)
                if (await branches.GetByIdAsync(id) is null)
                    return Responses.Error(422, $"Chi nhánh {id} không tồn tại.");
            var provinceIds = req.ProvinceIds ?? new List<Guid>();
            if (Endpoints.ProvinceCheck.Missing(db, provinceIds) is { } missingCreate)
                return missingCreate;

            // Mã khôi phục có ở tài khoản kế toán (mục 5.2).
            var recoveryKey = req.Role == UserRole.Accountant ? RecoveryKey.Generate() : null;
            var temporaryHash = PasswordHasher.Hash(req.TemporaryPassword);
            var user = new UserAccount(
                req.Username, req.FullName, req.Email, req.Role, temporaryHash,
                recoveryKey is null ? string.Empty : RecoveryKey.Hash(recoveryKey));
            user.GrantAccess(req.Role, req.AllBranches, branchIds, provinceIds);
            if (req.Permissions is { } perms)
                user.SetPermissions(req.Role == UserRole.Director ? Array.Empty<string>() : perms);
            user.SetTemporaryPassword(temporaryHash);

            users.Add(user);
            await uow.SaveChangesAsync();
            return Results.Ok(new { user = Views.UserView(user), recoveryKey });
        });

        admin.MapPut("/users/{id:guid}/access", async (Guid id, UpdateAccessRequest req, IUserRepository users, IBranchRepository branches, IUnitOfWork uow, AssetManager.Data.AppDbContext db) =>
        {
            var user = await users.GetByIdAsync(id);
            if (user is null)
                return Responses.Error(404, "Không tìm thấy tài khoản.");

            if (user.Role == UserRole.Accountant && user.IsActive && req.Role != UserRole.Accountant
                && await users.CountActiveAccountantsAsync() <= 1)
                return Responses.Error(422, "Phải còn ít nhất một kế toán đang hoạt động.");

            var branchIds = req.BranchIds ?? new List<Guid>();
            foreach (var branchId in branchIds)
                if (await branches.GetByIdAsync(branchId) is null)
                    return Responses.Error(422, $"Chi nhánh {branchId} không tồn tại.");
            var provinceIds = req.ProvinceIds ?? new List<Guid>();
            if (Endpoints.ProvinceCheck.Missing(db, provinceIds) is { } missingUpdate)
                return missingUpdate;
            // Không để mất kế toán trưởng cuối cùng (kế toán có phạm vi toàn bộ quản trị tài khoản).
            if (user.Role == UserRole.Accountant && user.AllBranches && user.IsActive && !(req.Role == UserRole.Accountant && req.AllBranches)
                && db.Users.Count(u => u.Role == UserRole.Accountant && u.IsActive && u.Id != user.Id && u.AllBranches) == 0)
                return Responses.Error(422, "Phải còn ít nhất một kế toán có quyền toàn bộ (kế toán trưởng).");

            user.GrantAccess(req.Role, req.AllBranches, branchIds, provinceIds);
            if (req.Permissions is { } perms)
                user.SetPermissions(req.Role == UserRole.Director ? Array.Empty<string>() : perms);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.UserView(user));
        });

        admin.MapPost("/users/{id:guid}/deactivate", async (Guid id, IUserRepository users, ISessionRepository sessions, IUnitOfWork uow) =>
        {
            var user = await users.GetByIdAsync(id);
            if (user is null)
                return Responses.Error(404, "Không tìm thấy tài khoản.");
            if (user.Role == UserRole.Accountant && user.IsActive && await users.CountActiveAccountantsAsync() <= 1)
                return Responses.Error(422, "Phải còn ít nhất một kế toán đang hoạt động.");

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

        // Thêm chi nhánh: chọn tỉnh có sẵn (hoặc tạo tỉnh mới bằng nút + trước đó), rồi gán thiết bị vào chi nhánh.
        admin.MapPost("/branches", async (CreateBranchRequest req, IBranchRepository branches, IUnitOfWork uow,
            AssetManager.Data.AppDbContext db, AssetManager.Api.Licensing.LicenseService lic) =>
        {
            if (await branches.CodeExistsAsync(req.Code))
                return Responses.Error(409, "Mã chi nhánh đã tồn tại.");
            if (req.ProvinceId is { } p && await db.Provinces.FindAsync(p) is null)
                return Responses.Error(422, "Tỉnh không tồn tại.");
            if (await AssetManager.Api.Licensing.LicenseEndpoints.CheckBranchLimitAsync(lic, db) is { } limit)
                return Responses.Error(402, limit);
            var branch = new Branch(req.Code, req.Name);
            branch.Update(req.Name, req.ProvinceId, req.Address, req.ManagerName);
            branches.Add(branch);
            await uow.SaveChangesAsync();
            return Results.Ok(new { branch.Id, branch.Code, branch.Name, branch.ProvinceId, branch.Address, branch.ManagerName });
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

internal static class ProvinceCheck
{
    public static IResult? Missing(AssetManager.Data.AppDbContext db, IReadOnlyCollection<Guid> provinceIds)
    {
        foreach (var id in provinceIds)
            if (!db.Provinces.Any(p => p.Id == id))
                return Responses.Error(422, $"Tỉnh {id} không tồn tại.");
        return null;
    }
}
