using AssetManager.Data.Auditing;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Data;

public sealed class AppDbContext : DbContext
{
    private readonly ICurrentUser _currentUser;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser? currentUser = null)
        : base(options)
    {
        _currentUser = currentUser ?? NullCurrentUser.Instance;
    }

    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<TransferOrder> Transfers => Set<TransferOrder>();
    public DbSet<UserAccount> Users => Set<UserAccount>();
    public DbSet<UserSession> Sessions => Set<UserSession>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<CustodyChange> CustodyChanges => Set<CustodyChange>();
    public DbSet<MaintenanceRecord> MaintenanceRecords => Set<MaintenanceRecord>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Province> Provinces => Set<Province>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAuditIsAppendOnly();
        AddAuditRecords();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnsureAuditIsAppendOnly();
        AddAuditRecords();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnsureAuditIsAppendOnly()
    {
        if (ChangeTracker.Entries<AuditEntry>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Nhật ký kiểm toán chỉ được ghi thêm, không được sửa hoặc xóa.");
    }

    private void AddAuditRecords()
    {
        var now = DateTimeOffset.UtcNow;
        var userId = _currentUser.UserId;

        var entries = ChangeTracker.Entries()
            // Phiên đăng nhập được cập nhật ở mỗi yêu cầu, nên không ghi vào nhật ký để tránh nhiễu.
            .Where(e => e.Entity is not AuditEntry && e.Entity is not UserSession && !(e.Entity is AppSetting setting && IsUnaudited(setting.Key)) && (e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            .ToList();

        foreach (var entry in entries)
        {
            var action = entry.State switch
            {
                EntityState.Added => "Create",
                EntityState.Modified => "Update",
                _ => "Delete"
            };

            var changes = entry.Properties
                .Where(p => entry.State != EntityState.Modified || p.IsModified)
                .Select(p => p.Metadata.Name)
                .Where(name => !AuditEntry.SensitiveProperties.Contains(name))
                .ToList();

            var entityId = string.Join(":", entry.Metadata.FindPrimaryKey()!.Properties
                .Select(k => entry.Property(k.Name).CurrentValue?.ToString()));

            AuditLog.Add(new AuditEntry(userId, action, entry.Metadata.ClrType.Name, entityId, changes, now));
        }
    }

    /// <summary>Thiết lập không ghi nhật ký: lần hỏi bản quyền gần nhất, mã OTP (bản băm) và mật khẩu email (đã mã hóa).</summary>
    private static bool IsUnaudited(string key) =>
        key == "lic.lastSeen" || key == "smtp.password" || key.StartsWith("otp.", StringComparison.Ordinal);
}
