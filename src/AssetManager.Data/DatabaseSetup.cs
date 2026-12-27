using Microsoft.EntityFrameworkCore;

namespace AssetManager.Data;

/// <summary>
/// Khởi tạo cơ sở dữ liệu: áp dụng migration rồi tạo trigger chặn sửa và xóa nhật ký kiểm toán.
/// Trigger chỉ có trên SQL Server; DbContext vẫn chặn ở tầng ứng dụng cho mọi nhà cung cấp.
/// </summary>
public static class DatabaseSetup
{
    private const string AuditBlockUpdate = """
        CREATE OR ALTER TRIGGER dbo.TR_AuditLog_BlockUpdate ON dbo.AuditLog
        INSTEAD OF UPDATE AS
        BEGIN
            RAISERROR(N'Nhật ký kiểm toán chỉ được ghi thêm.', 16, 1);
            ROLLBACK TRANSACTION;
        END;
        """;

    private const string AuditBlockDelete = """
        CREATE OR ALTER TRIGGER dbo.TR_AuditLog_BlockDelete ON dbo.AuditLog
        INSTEAD OF DELETE AS
        BEGIN
            RAISERROR(N'Nhật ký kiểm toán chỉ được ghi thêm.', 16, 1);
            ROLLBACK TRANSACTION;
        END;
        """;

    public static async Task InitializeAsync(AppDbContext db, CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);
        await SeedDefaultAdminAsync(db, ct);

        if (db.Database.IsSqlServer())
        {
            await db.Database.ExecuteSqlRawAsync(AuditBlockUpdate, ct);
            await db.Database.ExecuteSqlRawAsync(AuditBlockDelete, ct);
        }
    }

    /// <summary>Tên đăng nhập và mật khẩu của tài khoản mặc định khi cơ sở dữ liệu chưa có tài khoản nào.</summary>
    public const string DefaultAdminUsername = "admin";
    public const string DefaultAdminPassword = "Admin";

    /// <summary>
    /// Tạo tài khoản kế toán trưởng mặc định admin/Admin nếu chưa có tài khoản nào.
    /// Tài khoản bị buộc đổi mật khẩu ở lần đăng nhập đầu; mã khôi phục được cấp khi đổi.
    /// </summary>
    public static async Task<bool> SeedDefaultAdminAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct))
            return false;

        var hash = AssetManager.Domain.Security.PasswordHasher.Hash(DefaultAdminPassword);
        var admin = new AssetManager.Domain.UserAccount(
            DefaultAdminUsername, "Kế toán trưởng", null, AssetManager.Domain.UserRole.Accountant, hash, string.Empty);
        admin.GrantAccess(AssetManager.Domain.UserRole.Accountant, allBranches: true, Array.Empty<Guid>());
        admin.SetTemporaryPassword(hash);
        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
