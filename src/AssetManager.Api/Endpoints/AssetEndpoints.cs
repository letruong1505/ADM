using AssetManager.Api.Auth;
using AssetManager.Data.Repositories;
using AssetManager.Data.Auditing;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Endpoints;

public static class AssetEndpoints
{
    public static void MapAssetEndpoints(this WebApplication app)
    {
        // Đọc danh mục chi nhánh: mọi vai trò nghiệp vụ.
        app.MapGet("/api/branches", async (IBranchRepository branches) =>
                Results.Ok((await branches.ListAsync()).Select(b => new { b.Id, b.Code, b.Name })))
            .RequireAuthorization(Policies.BranchRead);

        app.MapGet("/api/branches/{id:guid}/departments", async (Guid id, IBranchRepository branches) =>
                Results.Ok((await branches.ListDepartmentsAsync(id)).Select(d => new { d.Id, d.BranchId, d.Name })))
            .RequireAuthorization(Policies.BranchRead);

        app.MapGet("/api/assets", async (BranchScopeService scope, IAssetRepository assets) =>
                Results.Ok((await assets.ListAsync(await scope.ScopeAsync())).Select(Views.AssetView)))
            .RequireAuthorization(Policies.BranchRead);

        app.MapGet("/api/assets/{id:guid}", async (Guid id, BranchScopeService scope, IAssetRepository assets) =>
        {
            var asset = await assets.GetByIdAsync(id);
            var s = await scope.ScopeAsync();
            if (asset is null || !Scope.Allows(s, asset.CurrentBranchId, asset.OwnerBranchId))
                return Results.NotFound();
            return Results.Ok(Views.AssetView(asset));
        }).RequireAuthorization(Policies.BranchRead);

        // Tìm theo mã vạch vừa quét (mã tài sản) hoặc số serial.
        app.MapGet("/api/assets/by-code/{code}", async (string code, BranchScopeService scope, AssetManager.Data.AppDbContext db) =>
        {
            var normalized = code.Trim().ToUpperInvariant();
            var s = await scope.ScopeAsync();
            var asset = await db.Assets.FirstOrDefaultAsync(a => a.Code == normalized)
                        ?? await db.Assets.FirstOrDefaultAsync(a => a.SerialNumber == code.Trim());
            if (asset is null || !Scope.Allows(s, asset.CurrentBranchId, asset.OwnerBranchId))
                return Responses.Error(404, $"Không tìm thấy thiết bị có mã {code.Trim()} trong phạm vi được giao.");
            return Results.Ok(Views.AssetView(asset));
        }).RequireAuthorization(Policies.BranchRead);

        // Ghi tăng: chỉ kế toán, trong phạm vi chi nhánh được giao.
        app.MapPost("/api/assets", async (CreateAssetRequest req, BranchScopeService scope, IBranchRepository branches, IAssetRepository assets,
            AssetManager.Data.AppDbContext db, IUnitOfWork uow) =>
        {
            if (!Scope.Allows(await scope.ScopeAsync(), req.OwnerBranchId))
                return Responses.Error(403, "Chi nhánh này nằm ngoài phạm vi được giao.");

            var branch = await branches.GetByIdAsync(req.OwnerBranchId);
            if (branch is null)
                return Responses.Error(422, "Chi nhánh không tồn tại.");
            if (req.DepartmentId is { } dep && !await branches.DepartmentBelongsToBranchAsync(dep, req.OwnerBranchId))
                return Responses.Error(422, "Vị trí (tầng/phòng) không thuộc chi nhánh đã chọn.");

            var details = req.Details;
            if (details is not null && Validation.CheckSuppliers(db, details) is { } bad)
                return bad;

            string code;
            if (string.IsNullOrWhiteSpace(req.Code))
            {
                var category = AssetCodes.NormalizeCategory(details?.Category);
                if (category is null)
                    return Responses.Error(422, "Chọn nhóm thiết bị để phần mềm tự sinh mã, hoặc tự nhập mã.");
                code = await AssetCodes.NextAsync(db, category, req.DepreciationStart.Year);
            }
            else
            {
                code = req.Code.Trim().ToUpperInvariant();
                if (!AssetCodes.IsValidManual(code))
                    return Responses.Error(422, "Mã chỉ gồm chữ không dấu, số và dấu gạch ngang, tối đa 40 ký tự (in được mã vạch Code128).");
            }
            if (await assets.GetByCodeAsync(code) is not null)
                return Responses.Error(409, "Mã tài sản đã tồn tại.");

            var asset = new Asset(code, req.Name, req.OwnerBranchId, req.Cost, req.UsefulLifeMonths, req.DepreciationStart);
            if (details is not null)
                asset.SetDetails(details.Category, details.AccountingKind, details.Model, details.SerialNumber, details.Quantity,
                    details.SupplierId, details.WarrantySupplierId, details.InvoiceNumber, details.PurchaseDate,
                    details.WarrantyMonths, details.WarrantyStart, details.Note);
            if (req.DepartmentId is not null)
                asset.PlaceAt(req.DepartmentId);
            assets.Add(asset);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.AssetView(asset));
        }).RequireAuthorization(Policies.AssetWrite);

        // Sửa thông tin chi tiết: nhóm, loại kế toán, serial, nhà cung cấp, bảo hành.
        app.MapPut("/api/assets/{id:guid}/details", async (Guid id, AssetDetails req, BranchScopeService scope, IAssetRepository assets,
            AssetManager.Data.AppDbContext db, IUnitOfWork uow) =>
        {
            var asset = await assets.GetByIdAsync(id);
            if (asset is null || !Scope.Allows(await scope.ScopeAsync(), asset.CurrentBranchId, asset.OwnerBranchId))
                return Results.NotFound();
            if (Validation.CheckSuppliers(db, req) is { } bad)
                return bad;
            asset.SetDetails(req.Category, req.AccountingKind, req.Model, req.SerialNumber, req.Quantity,
                req.SupplierId, req.WarrantySupplierId, req.InvoiceNumber, req.PurchaseDate, req.WarrantyMonths, req.WarrantyStart, req.Note);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.AssetView(asset));
        }).RequireAuthorization(Policies.AssetWrite);

        // Gán thiết bị vào tầng/phòng trong chi nhánh đang giữ (gán ban đầu, sắp xếp lại trong chi nhánh).
        app.MapPost("/api/assets/{id:guid}/location", async (Guid id, PlaceAssetRequest req, BranchScopeService scope, IAssetRepository assets,
            IBranchRepository branches, IUnitOfWork uow) =>
        {
            var asset = await assets.GetByIdAsync(id);
            if (asset is null || !Scope.Allows(await scope.ScopeAsync(), asset.CurrentBranchId))
                return Results.NotFound();
            if (req.DepartmentId is { } dep && !await branches.DepartmentBelongsToBranchAsync(dep, asset.CurrentBranchId))
                return Responses.Error(422, "Vị trí không thuộc chi nhánh đang giữ thiết bị. Muốn chuyển sang chi nhánh khác, lập phiếu điều chuyển.");
            asset.PlaceAt(req.DepartmentId);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.AssetView(asset));
        }).RequireAuthorization(Policies.AssetWrite);

        app.MapPost("/api/assets/{id:guid}/status", async (Guid id, ChangeStatusRequest req, BranchScopeService scope, IAssetRepository assets, IUnitOfWork uow) =>
        {
            var asset = await assets.GetByIdAsync(id);
            if (asset is null || !Scope.Allows(await scope.ScopeAsync(), asset.CurrentBranchId, asset.OwnerBranchId))
                return Results.NotFound();

            asset.MarkStatus(req.Status);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.AssetView(asset));
        }).RequireAuthorization(Policies.AssetWrite);

        // Đổi người quản lý hoặc phòng ban (mục 7.5). Chỉ kế toán, trong phạm vi chi nhánh được giao.
        app.MapPost("/api/assets/{id:guid}/custodian", async (Guid id, ChangeCustodianRequest req, BranchScopeService scope, IAssetRepository assets, IBranchRepository branches, ICustodyRepository custody, ICurrentUser me, IUnitOfWork uow) =>
        {
            var asset = await assets.GetByIdAsync(id);
            if (asset is null || !Scope.Allows(await scope.ScopeAsync(), asset.CurrentBranchId, asset.OwnerBranchId))
                return Results.NotFound();
            if (req.DepartmentId is { } deptId && !await branches.DepartmentBelongsToBranchAsync(deptId, asset.CurrentBranchId))
                return Responses.Error(422, "Phòng ban không thuộc chi nhánh đang giữ tài sản.");

            var change = asset.ChangeCustodian(
                req.DepartmentId, req.ManagerId, req.EffectiveDate, req.Reason, req.DocumentRef,
                me.UserId ?? Guid.Empty, DateTimeOffset.UtcNow);
            custody.Add(change);
            await uow.SaveChangesAsync();

            return Results.Ok(new { asset.Id, asset.ManagerId, asset.DepartmentId, historyId = change.Id });
        }).RequireAuthorization(Policies.AssetWrite);

        // Lịch sử người quản lý và phòng ban, mới nhất trước.
        app.MapGet("/api/assets/{id:guid}/custody-history", async (Guid id, BranchScopeService scope, IAssetRepository assets, ICustodyRepository custody) =>
        {
            var asset = await assets.GetByIdAsync(id);
            if (asset is null || !Scope.Allows(await scope.ScopeAsync(), asset.CurrentBranchId, asset.OwnerBranchId))
                return Results.NotFound();

            var items = await custody.ListForAssetAsync(id);
            return Results.Ok(items.Select(c => new
            {
                c.Id, c.EffectiveDate, c.FromDepartmentId, c.ToDepartmentId,
                c.FromManagerId, c.ToManagerId, c.Reason, c.DocumentRef, c.RecordedByUserId, c.RecordedAtUtc
            }));
        }).RequireAuthorization(Policies.BranchRead);
    }
}
