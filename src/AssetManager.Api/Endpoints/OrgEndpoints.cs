using AssetManager.Api.Auth;
using AssetManager.Api.Licensing;
using AssetManager.Data;
using AssetManager.Data.Repositories;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Endpoints;

/// <summary>Cây đơn vị: Tỉnh → Chi nhánh → Tầng/khu → Phòng, quầy, kho.</summary>
public static class OrgEndpoints
{
    public static void MapOrgEndpoints(this WebApplication app)
    {
        // Toàn bộ cây trong phạm vi người dùng: tỉnh có chi nhánh trong phạm vi, chi nhánh, vị trí.
        app.MapGet("/api/org", async (BranchScopeService scope, AppDbContext db) =>
        {
            var s = await scope.ScopeAsync();
            var all = await db.Branches.OrderBy(b => b.Code).ToListAsync();
            var branches = all.Where(b => Scope.Allows(s, b.Id)).ToList();
            var branchIds = branches.Select(b => b.Id).ToList();
            var provinces = await db.Provinces.OrderBy(p => p.Name).ToListAsync();
            if (s is not null)
            {
                var used = branches.Where(b => b.ProvinceId != null).Select(b => b.ProvinceId!.Value).ToHashSet();
                provinces = provinces.Where(p => used.Contains(p.Id)).ToList();
            }
            var locations = await db.Departments.Where(d => branchIds.Contains(d.BranchId)).OrderBy(d => d.Name).ToListAsync();
            return Results.Ok(new
            {
                provinces = provinces.Select(p => new { p.Id, p.Code, p.Name }),
                branches = branches.Select(b => new { b.Id, b.Code, b.Name, b.ProvinceId, b.Address, b.ManagerName }),
                locations = locations.Select(d => new { d.Id, d.BranchId, d.Name, d.Kind, d.ParentId })
            });
        }).RequireAuthorization(Policies.BranchRead);

        app.MapGet("/api/provinces", async (AppDbContext db) =>
                Results.Ok((await db.Provinces.OrderBy(p => p.Name).ToListAsync()).Select(p => new { p.Id, p.Code, p.Name })))
            .RequireAuthorization(Policies.BranchRead);

        var admin = app.MapGroup("/api/admin").RequireAuthorization(Policies.Admin);

        // Nút "+" cạnh ô Tỉnh khi thêm chi nhánh.
        admin.MapPost("/provinces", async (CreateProvinceRequest req, AppDbContext db) =>
        {
            var code = (req.Code ?? string.Empty).Trim().ToUpperInvariant();
            if (await db.Provinces.AnyAsync(p => p.Code == code))
                return Responses.Error(409, "Mã tỉnh đã tồn tại.");
            var province = new Province(code, req.Name);
            db.Provinces.Add(province);
            await db.SaveChangesAsync();
            return Results.Ok(new { province.Id, province.Code, province.Name });
        });

        admin.MapDelete("/provinces/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var province = await db.Provinces.FindAsync(id);
            if (province is null) return Results.NotFound();
            if (await db.Branches.AnyAsync(b => b.ProvinceId == id))
                return Responses.Error(422, "Tỉnh còn chi nhánh, không xóa được.");
            db.Provinces.Remove(province);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        admin.MapPut("/branches/{id:guid}", async (Guid id, UpdateBranchRequest req, AppDbContext db) =>
        {
            var branch = await db.Branches.FindAsync(id);
            if (branch is null) return Results.NotFound();
            if (req.ProvinceId is { } p && !await db.Provinces.AnyAsync(x => x.Id == p))
                return Responses.Error(422, "Tỉnh không tồn tại.");
            branch.Update(req.Name, req.ProvinceId, req.Address, req.ManagerName);
            await db.SaveChangesAsync();
            return Results.Ok(new { branch.Id, branch.Code, branch.Name, branch.ProvinceId, branch.Address, branch.ManagerName });
        });

        // Tầng, phòng, quầy, kho: kế toán trong phạm vi chi nhánh.
        app.MapPost("/api/branches/{id:guid}/locations", async (Guid id, CreateDepartmentRequest req, BranchScopeService scope, AppDbContext db) =>
        {
            if (!Scope.Allows(await scope.ScopeAsync(), id))
                return Responses.Error(403, "Chi nhánh này nằm ngoài phạm vi được giao.");
            if (!await db.Branches.AnyAsync(b => b.Id == id))
                return Responses.Error(404, "Không tìm thấy chi nhánh.");
            if (req.ParentId is { } parent && !await db.Departments.AnyAsync(d => d.Id == parent && d.BranchId == id))
                return Responses.Error(422, "Tầng/khu cấp trên không thuộc chi nhánh này.");
            var name = (req.Name ?? string.Empty).Trim();
            if (await db.Departments.AnyAsync(d => d.BranchId == id && d.ParentId == req.ParentId && d.Name == name))
                return Responses.Error(409, "Đã có vị trí cùng tên ở cấp này.");
            var location = new Department(id, name, req.Kind, req.ParentId);
            db.Departments.Add(location);
            await db.SaveChangesAsync();
            return Results.Ok(new { location.Id, location.BranchId, location.Name, location.Kind, location.ParentId });
        }).RequireAuthorization(Policies.AssetWrite);

        app.MapPut("/api/locations/{id:guid}", async (Guid id, CreateDepartmentRequest req, BranchScopeService scope, AppDbContext db) =>
        {
            var location = await db.Departments.FindAsync(id);
            if (location is null || !Scope.Allows(await scope.ScopeAsync(), location.BranchId))
                return Results.NotFound();
            location.Rename(req.Name);
            await db.SaveChangesAsync();
            return Results.Ok(new { location.Id, location.BranchId, location.Name, location.Kind, location.ParentId });
        }).RequireAuthorization(Policies.AssetWrite);

        app.MapDelete("/api/locations/{id:guid}", async (Guid id, BranchScopeService scope, AppDbContext db) =>
        {
            var location = await db.Departments.FindAsync(id);
            if (location is null || !Scope.Allows(await scope.ScopeAsync(), location.BranchId))
                return Results.NotFound();
            if (await db.Departments.AnyAsync(d => d.ParentId == id))
                return Responses.Error(422, "Vị trí còn phòng bên trong, không xóa được.");
            if (await db.Assets.AnyAsync(a => a.DepartmentId == id))
                return Responses.Error(422, "Vị trí còn thiết bị, chuyển thiết bị đi trước khi xóa.");
            db.Departments.Remove(location);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization(Policies.AssetWrite);

        app.MapGet("/api/asset-categories", () =>
                Results.Ok(AssetCodes.Categories.Select(c => new { code = c.Code, name = c.Name })))
            .RequireAuthorization(Policies.BranchRead);
    }
}
