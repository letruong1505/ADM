using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Data.Repositories;

public interface IBranchRepository
{
    Task<IReadOnlyList<Branch>> ListAsync(CancellationToken ct = default);
    Task<Branch?> GetByIdAsync(Guid id, CancellationToken ct = default);
    void Add(Branch branch);
}

public interface IAssetRepository
{
    Task<Asset?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Asset?> GetByCodeAsync(string code, CancellationToken ct = default);
    Task<IReadOnlyList<Asset>> ListByCurrentBranchAsync(Guid branchId, CancellationToken ct = default);
    void Add(Asset asset);
}

public interface ITransferRepository
{
    /// <summary>Nạp phiếu kèm các dòng và tài sản của từng dòng.</summary>
    Task<TransferOrder?> GetWithLinesAsync(Guid id, CancellationToken ct = default);
    Task<bool> NumberExistsAsync(string number, CancellationToken ct = default);
    void Add(TransferOrder order);
}

public interface IUserRepository
{
    Task<UserAccount?> GetByUsernameAsync(string username, CancellationToken ct = default);
    Task<bool> AnyAsync(CancellationToken ct = default);
    void Add(UserAccount user);
}

/// <summary>Một điểm lưu thay đổi duy nhất cho mọi repository trong cùng một thao tác.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

internal sealed class EfUnitOfWork(AppDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class BranchRepository(AppDbContext db) : IBranchRepository
{
    public async Task<IReadOnlyList<Branch>> ListAsync(CancellationToken ct = default) =>
        await db.Branches.OrderBy(b => b.Code).ToListAsync(ct);

    public Task<Branch?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Branches.FirstOrDefaultAsync(b => b.Id == id, ct);

    public void Add(Branch branch) => db.Branches.Add(branch);
}

internal sealed class AssetRepository(AppDbContext db) : IAssetRepository
{
    public Task<Asset?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<Asset?> GetByCodeAsync(string code, CancellationToken ct = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        return db.Assets.FirstOrDefaultAsync(a => a.Code == normalized, ct);
    }

    public async Task<IReadOnlyList<Asset>> ListByCurrentBranchAsync(Guid branchId, CancellationToken ct = default) =>
        await db.Assets.Where(a => a.CurrentBranchId == branchId).OrderBy(a => a.Code).ToListAsync(ct);

    public void Add(Asset asset) => db.Assets.Add(asset);
}

internal sealed class TransferRepository(AppDbContext db) : ITransferRepository
{
    public Task<TransferOrder?> GetWithLinesAsync(Guid id, CancellationToken ct = default) =>
        db.Transfers
            .Include("_lines.Asset")
            .FirstOrDefaultAsync(t => t.Id == id, ct);

    public Task<bool> NumberExistsAsync(string number, CancellationToken ct = default) =>
        db.Transfers.AnyAsync(t => t.Number == number.Trim(), ct);

    public void Add(TransferOrder order) => db.Transfers.Add(order);
}

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<UserAccount?> GetByUsernameAsync(string username, CancellationToken ct = default)
    {
        var normalized = username.Trim().ToLowerInvariant();
        return db.Users.FirstOrDefaultAsync(u => u.Username == normalized, ct);
    }

    public Task<bool> AnyAsync(CancellationToken ct = default) => db.Users.AnyAsync(ct);

    public void Add(UserAccount user) => db.Users.Add(user);
}
