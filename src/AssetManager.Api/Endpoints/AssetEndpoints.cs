using AssetManager.Api.Auth;
using AssetManager.Data.Repositories;
using AssetManager.Domain;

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

        // Ghi tăng: chỉ kế toán, trong phạm vi chi nhánh được giao.
        app.MapPost("/api/assets", async (CreateAssetRequest req, BranchScopeService scope, IBranchRepository branches, IAssetRepository assets, IUnitOfWork uow) =>
        {
            if (!Scope.Allows(await scope.ScopeAsync(), req.OwnerBranchId))
                return Responses.Error(403, "Chi nhánh này nằm ngoài phạm vi được giao.");

            var branch = await branches.GetByIdAsync(req.OwnerBranchId);
            if (branch is null)
                return Responses.Error(422, "Chi nhánh không tồn tại.");

            var code = req.Code.Trim().ToUpperInvariant();
            if (!code.StartsWith(branch.Code + "-", StringComparison.Ordinal))
                return Responses.Error(422, $"Mã tài sản phải có tiền tố mã chi nhánh, ví dụ {branch.Code}-TSCD-000001.");
            if (await assets.GetByCodeAsync(code) is not null)
                return Responses.Error(409, "Mã tài sản đã tồn tại.");

            var asset = new Asset(code, req.Name, req.OwnerBranchId, req.Cost, req.UsefulLifeMonths, req.DepreciationStart);
            assets.Add(asset);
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
    }
}
