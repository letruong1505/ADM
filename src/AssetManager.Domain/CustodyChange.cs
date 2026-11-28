namespace AssetManager.Domain;

/// <summary>
/// Lịch sử đổi người quản lý hoặc phòng ban của tài sản (mục 7.5). Chỉ ghi thêm, không sửa, không xóa.
/// </summary>
public sealed class CustodyChange
{
    private CustodyChange()
    {
        Reason = string.Empty;
    }

    internal CustodyChange(
        Guid assetId,
        DateOnly effectiveDate,
        Guid? fromDepartmentId,
        Guid? toDepartmentId,
        Guid? fromManagerId,
        Guid toManagerId,
        string reason,
        string? documentRef,
        Guid recordedByUserId,
        DateTimeOffset recordedAtUtc)
    {
        Id = Guid.NewGuid();
        AssetId = assetId;
        EffectiveDate = effectiveDate;
        FromDepartmentId = fromDepartmentId;
        ToDepartmentId = toDepartmentId;
        FromManagerId = fromManagerId;
        ToManagerId = toManagerId;
        Reason = reason;
        DocumentRef = string.IsNullOrWhiteSpace(documentRef) ? null : documentRef.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedAtUtc = recordedAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid AssetId { get; private set; }

    /// <summary>Ngày hiệu lực do kế toán nhập; có thể ghi lùi nhưng không trước kỳ đã khóa gần nhất.</summary>
    public DateOnly EffectiveDate { get; private set; }

    public Guid? FromDepartmentId { get; private set; }
    public Guid? ToDepartmentId { get; private set; }
    public Guid? FromManagerId { get; private set; }
    public Guid ToManagerId { get; private set; }
    public string Reason { get; private set; }
    public string? DocumentRef { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }
}
