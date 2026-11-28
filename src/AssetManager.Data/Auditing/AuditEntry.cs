using System.Text.Json;

namespace AssetManager.Data.Auditing;

/// <summary>
/// Một dòng nhật ký kiểm toán. Chỉ ghi thêm: DbContext và trigger SQL Server đều chặn sửa và xóa.
/// Chỉ lưu tên các trường đã thay đổi, không lưu giá trị, để không lộ mật khẩu hay dữ liệu nhạy cảm.
/// </summary>
public sealed class AuditEntry
{
    public static readonly IReadOnlySet<string> SensitiveProperties =
        new HashSet<string>(StringComparer.Ordinal) { "PasswordHash", "RecoveryKeyHash", "RowVersion" };

    private AuditEntry()
    {
        Action = string.Empty;
        EntityType = string.Empty;
        EntityId = string.Empty;
        Changes = "[]";
    }

    public AuditEntry(Guid? userId, string action, string entityType, string entityId, IReadOnlyList<string> changes, DateTimeOffset occurredAtUtc)
    {
        Id = Guid.NewGuid();
        OccurredAtUtc = occurredAtUtc;
        UserId = userId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Changes = JsonSerializer.Serialize(changes);
    }

    public Guid Id { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public Guid? UserId { get; }
    public string Action { get; }
    public string EntityType { get; }
    public string EntityId { get; }
    public string Changes { get; }
}
