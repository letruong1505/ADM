namespace AssetManager.Domain;

/// <summary>Loại công việc vận hành ghi cho một thiết bị.</summary>
public enum MaintenanceKind
{
    /// <summary>Sửa chữa khi hỏng.</summary>
    Repair,

    /// <summary>Thay linh kiện (ví dụ củ loa, quạt, nguồn).</summary>
    PartReplacement,

    /// <summary>Bảo dưỡng định kỳ (vệ sinh máy lạnh, kiểm tra PCCC...).</summary>
    Maintenance,

    /// <summary>Đổi mới: thay cả thiết bị bằng thiết bị khác.</summary>
    Renewal
}

public enum MaintenanceStatus
{
    InProgress,
    Done
}

/// <summary>
/// Sổ vận hành của thiết bị: sửa chữa, thay linh kiện, bảo dưỡng, đổi mới.
/// Ghi thêm và hoàn tất, không xóa, để giữ lịch sử chi phí và bảo hành.
/// </summary>
public sealed class MaintenanceRecord
{
    private MaintenanceRecord()
    {
        Description = string.Empty;
    }

    public MaintenanceRecord(
        Asset asset, MaintenanceKind kind, DateOnly startDate, string description, string? parts, decimal cost,
        Guid? supplierId, bool underWarranty, string? invoiceNumber, string? replacementCode, bool outOfService,
        Guid createdBy, DateTimeOffset createdAtUtc)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainRuleException("Phải ghi nội dung: hỏng gì, làm gì.");
        if (cost < 0)
            throw new DomainRuleException("Chi phí không được âm.");
        if (asset.Status is AssetStatus.Disposed or AssetStatus.Sold)
            throw new DomainRuleException($"Thiết bị {asset.Code} đã thanh lý hoặc nhượng bán.");
        if (kind == MaintenanceKind.PartReplacement && string.IsNullOrWhiteSpace(parts))
            throw new DomainRuleException("Thay linh kiện thì ghi tên linh kiện đã thay.");

        Id = Guid.NewGuid();
        AssetId = asset.Id;
        BranchId = asset.CurrentBranchId;
        Kind = kind;
        StartDate = startDate;
        Description = description.Trim();
        Parts = Clean(parts);
        Cost = cost;
        SupplierId = supplierId;
        UnderWarranty = underWarranty;
        InvoiceNumber = Clean(invoiceNumber);
        ReplacementCode = Clean(replacementCode);
        CreatedBy = createdBy;
        CreatedAtUtc = createdAtUtc;
        OutOfService = outOfService;

        // Mang thiết bị đi sửa: tạm ngừng dùng (trạng thái Đang sửa) đến khi hoàn tất.
        if (outOfService)
        {
            StatusBefore = asset.Status;
            asset.MarkStatus(AssetStatus.Repair);
        }
    }

    public Guid Id { get; private set; }
    public Guid AssetId { get; private set; }
    public Guid BranchId { get; private set; }
    public MaintenanceKind Kind { get; private set; }
    public MaintenanceStatus Status { get; private set; } = MaintenanceStatus.InProgress;
    public DateOnly StartDate { get; private set; }
    public DateOnly? EndDate { get; private set; }
    public string Description { get; private set; }
    public string? Parts { get; private set; }
    public decimal Cost { get; private set; }
    public Guid? SupplierId { get; private set; }
    public bool UnderWarranty { get; private set; }
    public string? InvoiceNumber { get; private set; }

    /// <summary>Đổi mới: mã thiết bị thay thế (nếu đã nhập thiết bị mới).</summary>
    public string? ReplacementCode { get; private set; }
    public string? Result { get; private set; }
    public bool OutOfService { get; private set; }
    public AssetStatus? StatusBefore { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Số phiếu sửa chữa, ví dụ SC-2026-0001 (phiếu cũ trước 1.5.1 không có).</summary>
    public string? Number { get; private set; }

    /// <summary>Người báo hỏng hoặc đề nghị sửa (tên, bộ phận).</summary>
    public string? ReportedBy { get; private set; }

    /// <summary>Nội dung chi tiết: tình trạng, nguyên nhân, phương án sửa, ghi chú kỹ thuật.</summary>
    public string? Detail { get; private set; }

    /// <summary>Gắn số phiếu, người báo hỏng và nội dung chi tiết khi lập phiếu sửa chữa.</summary>
    public void SetTicket(string number, string? reportedBy, string? detail)
    {
        if (string.IsNullOrWhiteSpace(number))
            throw new DomainRuleException("Thiếu số phiếu.");
        if (detail is { Length: > 4000 })
            throw new DomainRuleException("Nội dung chi tiết dài quá 4000 ký tự.");
        Number = number.Trim();
        ReportedBy = Clean(reportedBy);
        Detail = Clean(detail);
    }

    /// <summary>Hoàn tất: ghi kết quả, chi phí cuối; thiết bị đang tạm ngừng thì trở lại trạng thái trước.</summary>
    public void Complete(Asset asset, DateOnly endDate, string? result, decimal? finalCost)
    {
        if (Status == MaintenanceStatus.Done)
            throw new DomainRuleException("Việc này đã hoàn tất.");
        if (asset.Id != AssetId)
            throw new DomainRuleException("Thiết bị không khớp.");
        if (endDate < StartDate)
            throw new DomainRuleException("Ngày xong không được trước ngày bắt đầu.");
        if (finalCost is < 0)
            throw new DomainRuleException("Chi phí không được âm.");

        Status = MaintenanceStatus.Done;
        EndDate = endDate;
        Result = Clean(result);
        if (finalCost is { } c) Cost = c;
        if (OutOfService && asset.Status == AssetStatus.Repair)
            asset.MarkStatus(StatusBefore ?? AssetStatus.InUse);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
