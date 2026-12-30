using AssetManager.Api.Auth;
using AssetManager.Data;
using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Endpoints;

/// <summary>Mục Vận hành: sổ sửa chữa, thay linh kiện, bảo dưỡng, đổi mới của từng thiết bị.</summary>
public static class MaintenanceEndpoints
{
    public static void MapMaintenanceEndpoints(this WebApplication app)
    {
        // Danh sách trong phạm vi chi nhánh; lọc theo thiết bị khi xem lịch sử một thiết bị.
        app.MapGet("/api/maintenance", async (Guid? assetId, BranchScopeService scope, AppDbContext db) =>
        {
            var s = await scope.ScopeAsync();
            var q = db.MaintenanceRecords.AsNoTracking().AsQueryable();
            if (s is not null) q = q.Where(m => s.Contains(m.BranchId));
            if (assetId is { } a) q = q.Where(m => m.AssetId == a);
            var rows = await q.OrderByDescending(m => m.StartDate).ThenByDescending(m => m.CreatedAtUtc).Take(2000).ToListAsync();
            var ids = rows.Select(r => r.AssetId).Distinct().ToList();
            var assets = await db.Assets.AsNoTracking().Where(x => ids.Contains(x.Id))
                .Select(x => new { x.Id, x.Code, x.Name }).ToDictionaryAsync(x => x.Id);
            return Results.Ok(rows.Select(m => View(m, assets.TryGetValue(m.AssetId, out var x) ? x.Code : "", assets.TryGetValue(m.AssetId, out var y) ? y.Name : "")));
        }).RequireAuthorization(Policies.BranchRead);

        app.MapPost("/api/maintenance", async (CreateMaintenanceRequest req, ICurrentUser me, BranchScopeService scope, IAssetRepository assets, AppDbContext db, IUnitOfWork uow) =>
        {
            var asset = await assets.GetByIdAsync(req.AssetId);
            if (asset is null || !Scope.Allows(await scope.ScopeAsync(), asset.CurrentBranchId))
                return Results.NotFound();
            if (req.SupplierId is { } sup && !await db.Suppliers.AnyAsync(x => x.Id == sup))
                return Responses.Error(422, "Đơn vị sửa chữa không có trong danh sách nhà cung cấp.");
            var record = new MaintenanceRecord(asset, req.Kind, req.StartDate, req.Description, req.Parts, req.Cost, req.SupplierId,
                req.UnderWarranty, req.InvoiceNumber, req.ReplacementCode, req.OutOfService,
                me.UserId ?? throw new UnauthorizedAccessException(), DateTimeOffset.UtcNow);
            // Số phiếu SC-năm-thứ tự, đánh tiếp theo phiếu lớn nhất trong năm.
            var prefix = $"SC-{req.StartDate.Year}-";
            var last = await db.MaintenanceRecords.AsNoTracking().Where(m => m.Number != null && m.Number.StartsWith(prefix))
                .Select(m => m.Number!).ToListAsync();
            var next = last.Select(n => int.TryParse(n[prefix.Length..], out var k) ? k : 0).DefaultIfEmpty(0).Max() + 1;
            record.SetTicket($"{prefix}{next:0000}", req.ReportedBy, req.Detail);
            db.MaintenanceRecords.Add(record);
            await uow.SaveChangesAsync();
            return Results.Ok(View(record, asset.Code, asset.Name));
        }).RequireAuthorization(Policies.OperationsWrite);

        app.MapPost("/api/maintenance/{id:guid}/complete", async (Guid id, CompleteMaintenanceRequest req, BranchScopeService scope, IAssetRepository assets, AppDbContext db, IUnitOfWork uow) =>
        {
            var record = await db.MaintenanceRecords.FindAsync(id);
            if (record is null || !Scope.Allows(await scope.ScopeAsync(), record.BranchId))
                return Results.NotFound();
            var asset = await assets.GetByIdAsync(record.AssetId);
            if (asset is null) return Results.NotFound();
            record.Complete(asset, req.EndDate, req.Result, req.Cost);
            await uow.SaveChangesAsync();
            return Results.Ok(View(record, asset.Code, asset.Name));
        }).RequireAuthorization(Policies.OperationsWrite);
    }

    private static object View(MaintenanceRecord m, string code, string name) => new
    {
        m.Id, m.AssetId, assetCode = code, assetName = name, m.BranchId, m.Kind, m.Status, m.StartDate, m.EndDate, m.Description,
        m.Parts, m.Cost, m.SupplierId, m.UnderWarranty, m.InvoiceNumber, m.ReplacementCode, m.Result, m.OutOfService,
        m.Number, m.ReportedBy, m.Detail, m.CreatedAtUtc
    };
}
