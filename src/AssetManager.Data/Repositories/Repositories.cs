using AssetManager.Data.Auditing;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Data.Repositories;

public interface IBranchRepository
{
    Task<IReadOnlyList<Branch>> ListAsync(CancellationToken ct = default);
    Task<Branch?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> CodeExistsAsync(string code, CancellationToken ct = default);
    Task<IReadOnlyList<Department>> ListDepartmentsAsync(Guid branchId, CancellationToken ct = default);
    Task<bool> DepartmentBelongsToBranchAsync(Guid departmentId, Guid branchId, CancellationToken ct = default);
    void Add(Branch branch);
    void AddDepartment(Department department);
}

public interface IAssetRepository
{
    Task<Asset?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Asset?> GetByCodeAsync(string code, CancellationToken ct = default);

    /// <summary>branchScope = null nghĩa là toàn bộ chi nhánh. Lọc ngay ở truy vấn, không lọc ở giao diện.</summary>
    Task<IReadOnlyList<Asset>> ListAsync(IReadOnlyCollection<Guid>? branchScope, CancellationToken ct = default);
    void Add(Asset asset);
}

public interface ITransferRepository
{
    Task<TransferOrder?> GetWithLinesAsync(Guid id, CancellationToken ct = default);

    /// <summary>Danh sách phiếu không nạp dòng chi tiết. branchScope = null nghĩa là toàn bộ.</summary>
    Task<IReadOnlyList<TransferOrder>> ListAsync(IReadOnlyCollection<Guid>? branchScope, CancellationToken ct = default);
    Task<bool> NumberExistsAsync(string number, CancellationToken ct = default);
    void Add(TransferOrder order);
}

public interface IUserRepository
{
    Task<UserAccount?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<UserAccount?> GetByUsernameAsync(string username, CancellationToken ct = default);
    Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken ct = default);
    Task<bool> AnyAsync(CancellationToken ct = default);
    Task<int> CountActiveAccountantsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> ListActiveAccountantIdsAsync(CancellationToken ct = default);
    void Add(UserAccount user);
}

public interface ISessionRepository
{
    Task<UserSession?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default);

    /// <summary>Thu hồi mọi phiên của người dùng. Cần gọi IUnitOfWork.SaveChangesAsync sau đó.</summary>
    Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default);
    void Add(UserSession session);
}

public interface ICustodyRepository
{
    Task<IReadOnlyList<CustodyChange>> ListForAssetAsync(Guid assetId, CancellationToken ct = default);
    void Add(CustodyChange change);
}

public interface INotificationRepository
{
    /// <summary>Thông báo mới nhất trước.</summary>
    Task<IReadOnlyList<Notification>> ListForUserAsync(Guid userId, int take, CancellationToken ct = default);

    /// <summary>Chỉ trả về thông báo thuộc về người dùng đó.</summary>
    Task<Notification?> GetForUserAsync(Guid id, Guid userId, CancellationToken ct = default);
    void Add(Notification notification);
}

public interface IAuditRepository
{
    Task<IReadOnlyList<AuditEntry>> ListRecentAsync(int take, CancellationToken ct = default);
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

public sealed class BranchRepository(AppDbContext db) : IBranchRepository
{
    public async Task<IReadOnlyList<Branch>> ListAsync(CancellationToken ct = default) =>
        await db.Branches.OrderBy(b => b.Code).ToListAsync(ct);

    public Task<Branch?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Branches.FirstOrDefaultAsync(b => b.Id == id, ct);

    public Task<bool> CodeExistsAsync(string code, CancellationToken ct = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        return db.Branches.AnyAsync(b => b.Code == normalized, ct);
    }

    public async Task<IReadOnlyList<Department>> ListDepartmentsAsync(Guid branchId, CancellationToken ct = default) =>
        await db.Departments.Where(d => d.BranchId == branchId).OrderBy(d => d.Name).ToListAsync(ct);

    public Task<bool> DepartmentBelongsToBranchAsync(Guid departmentId, Guid branchId, CancellationToken ct = default) =>
        db.Departments.AnyAsync(d => d.Id == departmentId && d.BranchId == branchId, ct);

    public void Add(Branch branch) => db.Branches.Add(branch);

    public void AddDepartment(Department department) => db.Departments.Add(department);
}

public sealed class AssetRepository(AppDbContext db) : IAssetRepository
{
    public Task<Asset?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<Asset?> GetByCodeAsync(string code, CancellationToken ct = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        return db.Assets.FirstOrDefaultAsync(a => a.Code == normalized, ct);
    }

    public async Task<IReadOnlyList<Asset>> ListAsync(IReadOnlyCollection<Guid>? branchScope, CancellationToken ct = default) =>
        await db.Assets
            .Where(a => branchScope == null
                        || branchScope.Contains(a.CurrentBranchId)
                        || branchScope.Contains(a.OwnerBranchId))
            .OrderBy(a => a.Code)
            .ToListAsync(ct);

    public void Add(Asset asset) => db.Assets.Add(asset);
}

public sealed class TransferRepository(AppDbContext db) : ITransferRepository
{
    public Task<TransferOrder?> GetWithLinesAsync(Guid id, CancellationToken ct = default) =>
        db.Transfers
            .Include("_lines.Asset")
            .FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<TransferOrder>> ListAsync(IReadOnlyCollection<Guid>? branchScope, CancellationToken ct = default) =>
        await db.Transfers
            .Where(t => branchScope == null
                        || branchScope.Contains(t.FromBranchId)
                        || branchScope.Contains(t.ToBranchId))
            .OrderByDescending(t => t.Number)
            .ToListAsync(ct);

    public Task<bool> NumberExistsAsync(string number, CancellationToken ct = default) =>
        db.Transfers.AnyAsync(t => t.Number == number.Trim(), ct);

    public void Add(TransferOrder order) => db.Transfers.Add(order);
}

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<UserAccount?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<UserAccount?> GetByUsernameAsync(string username, CancellationToken ct = default)
    {
        var normalized = username.Trim().ToLowerInvariant();
        return db.Users.FirstOrDefaultAsync(u => u.Username == normalized, ct);
    }

    public async Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken ct = default) =>
        await db.Users.OrderBy(u => u.Username).ToListAsync(ct);

    public Task<bool> AnyAsync(CancellationToken ct = default) => db.Users.AnyAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListActiveAccountantIdsAsync(CancellationToken ct = default) =>
        await db.Users.Where(u => u.Role == UserRole.Accountant && u.IsActive).Select(u => u.Id).ToListAsync(ct);

    public Task<int> CountActiveAccountantsAsync(CancellationToken ct = default) =>
        db.Users.CountAsync(u => u.Role == UserRole.Accountant && u.IsActive, ct);

    public void Add(UserAccount user) => db.Users.Add(user);
}

public sealed class SessionRepository(AppDbContext db) : ISessionRepository
{
    public Task<UserSession?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default) =>
        db.Sessions.FirstOrDefaultAsync(s => s.TokenHash == tokenHash, ct);

    public async Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var sessions = await db.Sessions
            .Where(s => s.UserId == userId && s.RevokedUtc == null)
            .ToListAsync(ct);
        foreach (var session in sessions)
            session.Revoke(now);
    }

    public void Add(UserSession session) => db.Sessions.Add(session);
}

public sealed class AuditRepository(AppDbContext db) : IAuditRepository
{
    public async Task<IReadOnlyList<AuditEntry>> ListRecentAsync(int take, CancellationToken ct = default) =>
        await db.AuditLog.OrderByDescending(a => a.OccurredAtUtc).Take(take).ToListAsync(ct);
}

public sealed class CustodyRepository(AppDbContext db) : ICustodyRepository
{
    public async Task<IReadOnlyList<CustodyChange>> ListForAssetAsync(Guid assetId, CancellationToken ct = default) =>
        await db.CustodyChanges
            .Where(c => c.AssetId == assetId)
            .OrderByDescending(c => c.EffectiveDate)
            .ThenByDescending(c => c.RecordedAtUtc)
            .ToListAsync(ct);

    public void Add(CustodyChange change) => db.CustodyChanges.Add(change);
}

public sealed class NotificationRepository(AppDbContext db) : INotificationRepository
{
    public async Task<IReadOnlyList<Notification>> ListForUserAsync(Guid userId, int take, CancellationToken ct = default) =>
        await db.Notifications
            .Where(n => n.RecipientUserId == userId)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(take)
            .ToListAsync(ct);

    public Task<Notification?> GetForUserAsync(Guid id, Guid userId, CancellationToken ct = default) =>
        db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.RecipientUserId == userId, ct);

    public void Add(Notification notification) => db.Notifications.Add(notification);
}
