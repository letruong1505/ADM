using AssetManager.Data.Auditing;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AssetManager.Data;

// EF Core không ánh xạ theo quy ước các thuộc tính chỉ có getter (get-only), nên mọi thuộc tính
// như vậy được khai báo tường minh bằng b.Property(...). Thiếu một dòng sẽ làm cột biến mất khi nạp lại.

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> b)
    {
        b.ToTable("Branches");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> b)
    {
        b.ToTable("Departments");
        b.HasKey(x => x.Id);
        b.Property(x => x.BranchId);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.BranchId, x.Name }).IsUnique();
    }
}

internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> b)
    {
        b.ToTable("Assets");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(50).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Name).HasMaxLength(300).IsRequired();
        b.Property(x => x.OwnerBranchId);
        b.Property(x => x.CurrentBranchId);
        b.Property(x => x.DepartmentId);
        b.Property(x => x.ManagerId);
        b.Property(x => x.ActiveTransferId);
        b.Property(x => x.Cost).HasPrecision(18, 0);
        b.Property(x => x.UsefulLifeMonths);
        b.Property(x => x.DepreciationStart);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);

        // Trạng thái trước khi khóa cho điều chuyển: cần lưu để mở khóa đúng sau khi nạp lại.
        b.Property<AssetStatus>("_statusBeforeLock")
            .HasColumnName("StatusBeforeLock")
            .HasConversion<string>()
            .HasMaxLength(20);

        // Khóa lạc quan: hai người cùng gán tài sản vào hai phiếu sẽ có một người bị từ chối.
        b.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class TransferOrderConfiguration : IEntityTypeConfiguration<TransferOrder>
{
    public void Configure(EntityTypeBuilder<TransferOrder> b)
    {
        b.ToTable("TransferOrders");
        b.HasKey(x => x.Id);
        b.Property(x => x.Number).HasMaxLength(50).IsRequired();
        b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.FromBranchId);
        b.Property(x => x.ToBranchId);
        b.Property(x => x.ToDepartmentId);
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.EffectiveDate);
        b.Property(x => x.CreatedBy);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.DispatchedOn);
        b.Property(x => x.CompletedOn);

        // Lines là thuộc tính chỉ đọc bọc danh sách _lines; EF ánh xạ trực tiếp trường này.
        b.Ignore(x => x.Lines);
        b.HasMany<TransferLine>("_lines")
            .WithOne()
            .HasForeignKey("TransferOrderId")
            .OnDelete(DeleteBehavior.Cascade);
        b.Navigation("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);

        b.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class TransferLineConfiguration : IEntityTypeConfiguration<TransferLine>
{
    public void Configure(EntityTypeBuilder<TransferLine> b)
    {
        b.ToTable("TransferLines");
        b.Property<Guid>("TransferOrderId");
        b.Property<Guid>("AssetId");
        b.HasKey("TransferOrderId", "AssetId");
        b.HasOne(x => x.Asset).WithMany().HasForeignKey("AssetId").OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Result).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Note).HasMaxLength(500);
    }
}

internal sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> b)
    {
        b.ToTable("Users");
        b.HasKey(x => x.Id);
        b.Property(x => x.Username).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Username).IsUnique();
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.AllBranches);
        b.Property(x => x.IsActive);
        b.Property(x => x.MustChangePassword);
        b.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
        b.Property(x => x.RecoveryKeyHash).HasMaxLength(500).IsRequired();
        b.Property(x => x.FailedLoginCount);
        b.Property(x => x.LockedUntilUtc);

        // Danh sách chi nhánh được lưu dạng chuỗi GUID ngăn cách bằng dấu phẩy.
        b.Ignore(x => x.BranchIds);
        b.Property<string>("_branchIdsCsv").HasColumnName("BranchIds").HasMaxLength(4000);
    }
}

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> b)
    {
        b.ToTable("Sessions");
        b.HasKey(x => x.Id);
        b.Property(x => x.UserId);
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.Property(x => x.CreatedUtc);
        b.Property(x => x.LastSeenUtc);
        b.Property(x => x.RevokedUtc);
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.ToTable("AuditLog");
        b.HasKey(x => x.Id);
        // Lưu dạng số ticks UTC để sắp xếp được trên mọi nhà cung cấp (SQLite không sắp xếp DateTimeOffset).
        b.Property(x => x.OccurredAtUtc)
            .HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
        b.Property(x => x.UserId);
        b.Property(x => x.Action).HasMaxLength(20).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(200).IsRequired();
        b.Property(x => x.Changes).IsRequired();
        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasIndex(x => x.OccurredAtUtc);
    }
}

internal sealed class CustodyChangeConfiguration : IEntityTypeConfiguration<CustodyChange>
{
    public void Configure(EntityTypeBuilder<CustodyChange> b)
    {
        b.ToTable("CustodyChanges");
        b.HasKey(x => x.Id);
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.DocumentRef).HasMaxLength(200);
        b.Property(x => x.RecordedAtUtc).HasConversion(v => v.UtcTicks, t => new DateTimeOffset(t, TimeSpan.Zero));
        b.HasIndex(x => new { x.AssetId, x.EffectiveDate });
    }
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.HasKey(x => x.Id);
        b.Property(x => x.Message).HasMaxLength(1000).IsRequired();
        b.Property(x => x.CreatedAtUtc).HasConversion(v => v.UtcTicks, t => new DateTimeOffset(t, TimeSpan.Zero));
        b.Property(x => x.ReadAtUtc).HasConversion(v => v == null ? (long?)null : v.Value.UtcTicks, t => t == null ? (DateTimeOffset?)null : new DateTimeOffset(t.Value, TimeSpan.Zero));
        b.HasIndex(x => new { x.RecipientUserId, x.CreatedAtUtc });
    }
}
