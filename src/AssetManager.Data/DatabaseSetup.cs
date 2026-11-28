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

        if (db.Database.IsSqlServer())
        {
            await db.Database.ExecuteSqlRawAsync(AuditBlockUpdate, ct);
            await db.Database.ExecuteSqlRawAsync(AuditBlockDelete, ct);
        }
    }
}
