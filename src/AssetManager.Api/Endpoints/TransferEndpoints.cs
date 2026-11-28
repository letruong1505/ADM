using AssetManager.Api.Auth;
using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;
using AssetManager.Domain;

namespace AssetManager.Api.Endpoints;

public static class TransferEndpoints
{
    public static void MapTransferEndpoints(this WebApplication app)
    {
        var read = app.MapGroup("/api/transfers").RequireAuthorization(Policies.BranchRead);
        var write = app.MapGroup("/api/transfers").RequireAuthorization(Policies.AssetWrite);

        read.MapGet("/", async (BranchScopeService scope, ITransferRepository transfers) =>
            Results.Ok((await transfers.ListAsync(await scope.ScopeAsync())).Select(Views.TransferView)));

        read.MapGet("/{id:guid}", async (Guid id, BranchScopeService scope, ITransferRepository transfers) =>
        {
            var (transfer, _) = await LoadVisibleAsync(id, transfers, scope);
            return transfer is null ? Results.NotFound() : Results.Ok(Views.TransferView(transfer));
        });

        // Lập phiếu: kế toán chi nhánh gửi.
        write.MapPost("/", async (CreateTransferRequest req, ICurrentUser me, BranchScopeService scope, ITransferRepository transfers, IBranchRepository branches, IUnitOfWork uow) =>
        {
            if (!Scope.Allows(await scope.ScopeAsync(), req.FromBranchId))
                return Responses.Error(403, "Chi nhánh gửi nằm ngoài phạm vi được giao.");
            if (await transfers.NumberExistsAsync(req.Number))
                return Responses.Error(409, "Số phiếu đã tồn tại.");
            if (req.ToDepartmentId is { } dep && !await branches.DepartmentBelongsToBranchAsync(dep, req.ToBranchId))
                return Responses.Error(422, "Phòng ban đích không thuộc chi nhánh nhận.");

            var userId = me.UserId ?? throw new UnauthorizedAccessException();
            var transfer = new TransferOrder(req.Number, req.Kind, req.FromBranchId, req.ToBranchId,
                req.ToDepartmentId, req.Reason, req.EffectiveDate, userId);
            transfers.Add(transfer);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.TransferView(transfer));
        });

        write.MapPost("/{id:guid}/assets", async (Guid id, AssetIdRequest req, BranchScopeService scope, ITransferRepository transfers, IAssetRepository assets, IUnitOfWork uow) =>
        {
            var (transfer, s) = await LoadVisibleAsync(id, transfers, scope);
            if (transfer is null) return Results.NotFound();
            if (!Scope.Allows(s, transfer.FromBranchId)) return Responses.Error(403, "Chỉ kế toán chi nhánh gửi được thêm tài sản.");

            var asset = await assets.GetByIdAsync(req.AssetId);
            if (asset is null) return Results.NotFound();
            transfer.AddAsset(asset);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.TransferView(transfer));
        });

        write.MapDelete("/{id:guid}/assets/{assetId:guid}", async (Guid id, Guid assetId, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow) =>
        {
            var (transfer, s) = await LoadVisibleAsync(id, transfers, scope);
            if (transfer is null) return Results.NotFound();
            if (!Scope.Allows(s, transfer.FromBranchId)) return Responses.Error(403, "Chỉ kế toán chi nhánh gửi được bỏ tài sản.");

            var asset = FindAsset(transfer, assetId);
            if (asset is null) return Results.NotFound();
            transfer.RemoveAsset(asset);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.TransferView(transfer));
        });

        write.MapPost("/{id:guid}/submit", (Guid id, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow) =>
            ApplyFromSide(id, scope, transfers, uow, t => t.Submit()));

        write.MapPost("/{id:guid}/cancel", (Guid id, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow) =>
            ApplyFromSide(id, scope, transfers, uow, t => t.Cancel()));

        // Xác nhận xuất kho và vận chuyển: kế toán chi nhánh gửi.
        write.MapPost("/{id:guid}/dispatch", (Guid id, DateRequest req, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow) =>
            ApplyFromSide(id, scope, transfers, uow, t => t.Dispatch(req.Date)));

        // Nhận hàng: kế toán chi nhánh nhận.
        write.MapPost("/{id:guid}/arrived", (Guid id, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow) =>
            ApplyToSide(id, scope, transfers, uow, t => t.MarkArrived()));

        write.MapPost("/{id:guid}/receive", async (Guid id, AssetIdRequest req, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow) =>
        {
            var (transfer, s) = await LoadVisibleAsync(id, transfers, scope);
            if (transfer is null) return Results.NotFound();
            if (!Scope.Allows(s, transfer.ToBranchId)) return Responses.Error(403, "Chỉ kế toán chi nhánh nhận được xác nhận.");

            var asset = FindAsset(transfer, req.AssetId);
            if (asset is null) return Results.NotFound();
            transfer.ConfirmReceived(asset);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.TransferView(transfer));
        });

        write.MapPost("/{id:guid}/discrepancy", async (Guid id, DiscrepancyRequest req, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow) =>
        {
            var (transfer, s) = await LoadVisibleAsync(id, transfers, scope);
            if (transfer is null) return Results.NotFound();
            if (!Scope.Allows(s, transfer.ToBranchId)) return Responses.Error(403, "Chỉ kế toán chi nhánh nhận được báo chênh lệch.");

            var asset = FindAsset(transfer, req.AssetId);
            if (asset is null) return Results.NotFound();
            transfer.ReportDiscrepancy(asset, req.Note);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.TransferView(transfer));
        });

        // Hoàn tất: kế toán chi nhánh nhận. Kế toán bên gửi không tự đóng phiếu liên chi nhánh.
        write.MapPost("/{id:guid}/complete", async (Guid id, DateRequest req, ICurrentUser me, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow) =>
        {
            var (transfer, s) = await LoadVisibleAsync(id, transfers, scope);
            if (transfer is null) return Results.NotFound();
            if (!Scope.Allows(s, transfer.ToBranchId)) return Responses.Error(403, "Chỉ kế toán chi nhánh nhận được hoàn tất phiếu.");
            if (transfer.Kind != TransferKind.Internal && me.UserId == transfer.CreatedBy)
                return Responses.Error(403, "Kế toán bên gửi không tự đóng phiếu liên chi nhánh.");

            transfer.Complete(req.Date);
            await uow.SaveChangesAsync();
            return Results.Ok(Views.TransferView(transfer));
        });
    }

    /// <summary>Nạp phiếu nếu người dùng thấy được (gửi hoặc nhận nằm trong phạm vi).</summary>
    private static async Task<(TransferOrder? Transfer, IReadOnlyCollection<Guid>? Scope)> LoadVisibleAsync(
        Guid id, ITransferRepository transfers, BranchScopeService scope)
    {
        var s = await scope.ScopeAsync();
        var transfer = await transfers.GetWithLinesAsync(id);
        var visible = transfer is not null && Scope.Allows(s, transfer.FromBranchId, transfer.ToBranchId);
        return (visible ? transfer : null, s);
    }

    private static async Task<IResult> ApplyFromSide(Guid id, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow, Action<TransferOrder> action)
    {
        var (transfer, s) = await LoadVisibleAsync(id, transfers, scope);
        if (transfer is null) return Results.NotFound();
        if (!Scope.Allows(s, transfer.FromBranchId)) return Responses.Error(403, "Chỉ kế toán chi nhánh gửi được thực hiện bước này.");
        action(transfer);
        await uow.SaveChangesAsync();
        return Results.Ok(Views.TransferView(transfer));
    }

    private static async Task<IResult> ApplyToSide(Guid id, BranchScopeService scope, ITransferRepository transfers, IUnitOfWork uow, Action<TransferOrder> action)
    {
        var (transfer, s) = await LoadVisibleAsync(id, transfers, scope);
        if (transfer is null) return Results.NotFound();
        if (!Scope.Allows(s, transfer.ToBranchId)) return Responses.Error(403, "Chỉ kế toán chi nhánh nhận được thực hiện bước này.");
        action(transfer);
        await uow.SaveChangesAsync();
        return Results.Ok(Views.TransferView(transfer));
    }

    private static Asset? FindAsset(TransferOrder transfer, Guid assetId) =>
        transfer.Lines.FirstOrDefault(l => l.Asset.Id == assetId)?.Asset;
}
