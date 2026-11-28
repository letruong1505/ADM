namespace AssetManager.Domain;

/// <summary>
/// Tài sản cố định. Giữ các bất biến: một tài sản chỉ nằm trong một phiếu điều chuyển đang mở,
/// và chỉ đổi chi nhánh hiện tại khi phiếu hoàn tất.
/// </summary>
public sealed class Asset
{
    private AssetStatus _statusBeforeLock = AssetStatus.InStock;

    /// <summary>Dành cho EF Core khi nạp từ cơ sở dữ liệu; không dùng trong nghiệp vụ.</summary>
    private Asset()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Asset(
        string code,
        string name,
        Guid ownerBranchId,
        decimal cost,
        int usefulLifeMonths,
        DateOnly depreciationStart)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainRuleException("Mã tài sản không được để trống.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên tài sản không được để trống.");
        if (cost <= 0)
            throw new DomainRuleException("Nguyên giá phải lớn hơn 0.");
        if (usefulLifeMonths <= 0)
            throw new DomainRuleException("Thời gian khấu hao phải lớn hơn 0 tháng.");

        Id = Guid.NewGuid();
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        OwnerBranchId = ownerBranchId;
        CurrentBranchId = ownerBranchId;
        Cost = cost;
        UsefulLifeMonths = usefulLifeMonths;
        DepreciationStart = depreciationStart;
    }

    public Guid Id { get; }
    public string Code { get; }
    public string Name { get; }

    /// <summary>Chi nhánh sở hữu: cố định, dùng cho khấu hao và báo cáo tài chính.</summary>
    public Guid OwnerBranchId { get; }

    /// <summary>Chi nhánh hiện tại: nơi tài sản đang nằm thực tế.</summary>
    public Guid CurrentBranchId { get; private set; }

    public Guid? DepartmentId { get; private set; }
    public Guid? ManagerId { get; private set; }
    public AssetStatus Status { get; private set; } = AssetStatus.InStock;

    /// <summary>Phiếu điều chuyển đang giữ tài sản, null nếu không có phiếu mở.</summary>
    public Guid? ActiveTransferId { get; private set; }

    public decimal Cost { get; }
    public int UsefulLifeMonths { get; }
    public DateOnly DepreciationStart { get; }

    // ---------- Trạng thái thường ----------

    /// <summary>Đổi trạng thái (sửa chữa, chờ thanh lý...). Không cho phép khi tài sản đang trong phiếu mở.</summary>
    public void MarkStatus(AssetStatus status)
    {
        if (ActiveTransferId is not null)
            throw new DomainRuleException($"Tài sản {Code} đang nằm trong phiếu điều chuyển, không thể đổi trạng thái.");
        Status = status;
    }

    /// <summary>
    /// Đổi người quản lý và phòng ban (mục 7.5). Không đổi vị trí, không sinh phiếu điều chuyển.
    /// Bắt buộc có người nhận bàn giao và lý do; trả về bản ghi lịch sử để lưu cùng tài sản.
    /// </summary>
    public CustodyChange ChangeCustodian(
        Guid? departmentId,
        Guid managerId,
        DateOnly effectiveDate,
        string reason,
        string? documentRef,
        Guid recordedByUserId,
        DateTimeOffset now)
    {
        if (Status is AssetStatus.Disposed or AssetStatus.Sold)
            throw new DomainRuleException($"Tài sản {Code} đã thanh lý hoặc nhượng bán, không thể đổi người quản lý.");
        if (managerId == Guid.Empty)
            throw new DomainRuleException("Tài sản không được để trống người quản lý. Chọn người nhận bàn giao.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleException("Cần ghi lý do đổi người quản lý hoặc phòng ban.");
        if (ManagerId == managerId && DepartmentId == departmentId)
            throw new DomainRuleException("Người quản lý và phòng ban không thay đổi.");

        var change = new CustodyChange(
            Id, effectiveDate, DepartmentId, departmentId, ManagerId, managerId,
            reason.Trim(), documentRef, recordedByUserId, now);

        DepartmentId = departmentId;
        ManagerId = managerId;
        return change;
    }

    public void AssignTo(Guid? departmentId, Guid? managerId)
    {
        DepartmentId = departmentId;
        ManagerId = managerId;
    }

    // ---------- Khóa và mở khóa cho điều chuyển ----------

    internal void LockForTransfer(Guid transferId)
    {
        if (Status is AssetStatus.Disposed or AssetStatus.Sold or AssetStatus.Repair or AssetStatus.PendingDisposal)
            throw new DomainRuleException($"Tài sản {Code} đang ở trạng thái {Status}, không thể điều chuyển.");
        if (ActiveTransferId is { } active && active != transferId)
            throw new DomainRuleException($"Tài sản {Code} đang nằm trong một phiếu điều chuyển khác.");

        _statusBeforeLock = Status;
        ActiveTransferId = transferId;
    }

    internal void Unlock(Guid transferId)
    {
        if (ActiveTransferId == transferId)
        {
            ActiveTransferId = null;
            Status = _statusBeforeLock;
        }
    }

    internal void MarkInTransit(Guid transferId)
    {
        EnsureLockedBy(transferId);
        Status = AssetStatus.InTransit;
    }

    /// <summary>Hoàn tất điều chuyển: chuyển sang chi nhánh nhận và mở khóa.</summary>
    internal void CompleteMove(Guid transferId, Guid toBranchId, Guid? toDepartmentId)
    {
        EnsureLockedBy(transferId);
        CurrentBranchId = toBranchId;
        DepartmentId = toDepartmentId;
        Status = toDepartmentId is null ? AssetStatus.InStock : AssetStatus.InUse;
        ActiveTransferId = null;
    }

    /// <summary>Tài sản có chênh lệch khi nhận: giữ nguyên ở chi nhánh gửi và trả về trạng thái cũ.</summary>
    internal void ReturnToOrigin(Guid transferId)
    {
        EnsureLockedBy(transferId);
        Status = _statusBeforeLock;
        ActiveTransferId = null;
    }

    private void EnsureLockedBy(Guid transferId)
    {
        if (ActiveTransferId != transferId)
            throw new DomainRuleException($"Tài sản {Code} không thuộc phiếu này.");
    }

    // ---------- Khấu hao đường thẳng ----------

    /// <summary>Khấu hao hàng tháng, làm tròn xuống đến đồng. Tháng cuối sẽ bù phần dư.</summary>
    public decimal MonthlyDepreciation => Math.Floor(Cost / UsefulLifeMonths);

    /// <summary>Số tháng đã khấu hao tính đến ngày <paramref name="asOf"/>, bắt đầu từ tháng khấu hao đầu tiên.</summary>
    public int MonthsElapsed(DateOnly asOf)
    {
        if (asOf.Year < DepreciationStart.Year ||
            (asOf.Year == DepreciationStart.Year && asOf.Month < DepreciationStart.Month))
            return 0;
        var months = (asOf.Year - DepreciationStart.Year) * 12 + (asOf.Month - DepreciationStart.Month) + 1;
        return Math.Min(months, UsefulLifeMonths);
    }

    public decimal AccumulatedDepreciation(int monthsElapsed)
    {
        if (monthsElapsed <= 0) return 0;
        if (monthsElapsed >= UsefulLifeMonths) return Cost;
        return MonthlyDepreciation * monthsElapsed;
    }

    public decimal NetBookValue(int monthsElapsed) => Cost - AccumulatedDepreciation(monthsElapsed);
}
