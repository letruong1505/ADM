namespace AssetManager.Domain;

/// <summary>
/// Phiếu điều chuyển. Vòng đời:
/// Draft → AwaitingDispatch → InTransit → AwaitingReceipt → Completed, hoặc Cancelled trước khi xuất kho.
/// Chỉ kế toán thao tác phiếu; không có bước duyệt cấp quản lý.
/// </summary>
public sealed class TransferOrder
{
    private readonly List<TransferLine> _lines = new();

    /// <summary>Dành cho EF Core khi nạp từ cơ sở dữ liệu; không dùng trong nghiệp vụ.</summary>
    private TransferOrder()
    {
        Number = string.Empty;
        Reason = string.Empty;
    }

    public TransferOrder(
        string number,
        TransferKind kind,
        Guid fromBranchId,
        Guid toBranchId,
        Guid? toDepartmentId,
        string reason,
        DateOnly effectiveDate,
        Guid createdBy)
    {
        if (string.IsNullOrWhiteSpace(number))
            throw new DomainRuleException("Số phiếu không được để trống.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleException("Phải ghi lý do điều chuyển.");

        switch (kind)
        {
            case TransferKind.CrossBranch when fromBranchId == toBranchId:
                throw new DomainRuleException("Điều chuyển liên chi nhánh phải có chi nhánh gửi và chi nhánh nhận khác nhau.");
            case TransferKind.Internal when fromBranchId != toBranchId:
                throw new DomainRuleException("Điều chuyển nội bộ phải nằm trong cùng một chi nhánh.");
            case TransferKind.Internal when toDepartmentId is null:
                throw new DomainRuleException("Điều chuyển nội bộ phải chọn phòng ban hoặc vị trí đích.");
            case TransferKind.CustodianChange when fromBranchId != toBranchId:
                throw new DomainRuleException("Thay đổi người sử dụng không được đổi chi nhánh.");
        }

        Id = Guid.NewGuid();
        Number = number.Trim();
        Kind = kind;
        FromBranchId = fromBranchId;
        ToBranchId = toBranchId;
        ToDepartmentId = toDepartmentId;
        Reason = reason.Trim();
        EffectiveDate = effectiveDate;
        CreatedBy = createdBy;
    }

    public Guid Id { get; }
    public string Number { get; }
    public TransferKind Kind { get; }
    public Guid FromBranchId { get; }
    public Guid ToBranchId { get; }
    public Guid? ToDepartmentId { get; }
    public string Reason { get; }
    public DateOnly EffectiveDate { get; }
    public Guid CreatedBy { get; }

    public TransferStatus Status { get; private set; } = TransferStatus.Draft;
    public DateOnly? DispatchedOn { get; private set; }
    public DateOnly? CompletedOn { get; private set; }

    public IReadOnlyList<TransferLine> Lines => _lines;

    // ---------- Soạn phiếu (Draft) ----------

    public void AddAsset(Asset asset)
    {
        RequireStatus(TransferStatus.Draft);
        if (_lines.Any(l => l.Asset.Id == asset.Id))
            throw new DomainRuleException($"Tài sản {asset.Code} đã có trong phiếu.");
        if (Kind != TransferKind.CustodianChange && asset.CurrentBranchId != FromBranchId)
            throw new DomainRuleException($"Tài sản {asset.Code} không nằm ở chi nhánh gửi.");

        asset.LockForTransfer(Id);
        _lines.Add(new TransferLine(asset));
    }

    public void RemoveAsset(Asset asset)
    {
        RequireStatus(TransferStatus.Draft);
        var line = FindLine(asset);
        _lines.Remove(line);
        asset.Unlock(Id);
    }

    public void Submit()
    {
        RequireStatus(TransferStatus.Draft);
        if (_lines.Count == 0)
            throw new DomainRuleException("Phiếu chưa có tài sản nào.");
        Status = TransferStatus.AwaitingDispatch;
    }

    /// <summary>Hủy phiếu. Chỉ được hủy trước khi xuất kho; sau đó phải lập phiếu điều ngược.</summary>
    public void Cancel()
    {
        if (Status is not (TransferStatus.Draft or TransferStatus.AwaitingDispatch))
            throw new DomainRuleException("Chỉ hủy được phiếu trước khi xuất kho.");

        foreach (var line in _lines)
            line.Asset.Unlock(Id);
        Status = TransferStatus.Cancelled;
    }

    // ---------- Vận chuyển và nhận ----------

    public void Dispatch(DateOnly date)
    {
        RequireStatus(TransferStatus.AwaitingDispatch);
        foreach (var line in _lines)
            line.Asset.MarkInTransit(Id);
        DispatchedOn = date;
        Status = TransferStatus.InTransit;
    }

    public void MarkArrived()
    {
        RequireStatus(TransferStatus.InTransit);
        Status = TransferStatus.AwaitingReceipt;
    }

    public void ConfirmReceived(Asset asset)
    {
        RequireStatus(TransferStatus.AwaitingReceipt);
        var line = FindLine(asset);
        if (line.Result != LineResult.Pending)
            throw new DomainRuleException($"Tài sản {asset.Code} đã được xử lý khi nhận.");
        line.Result = LineResult.Received;
    }

    /// <summary>Ghi nhận thiếu hoặc hư hỏng. Tài sản sẽ không chuyển đi và được đánh dấu để xử lý.</summary>
    public void ReportDiscrepancy(Asset asset, string note)
    {
        RequireStatus(TransferStatus.AwaitingReceipt);
        if (string.IsNullOrWhiteSpace(note))
            throw new DomainRuleException("Phải ghi chú khi báo chênh lệch.");
        var line = FindLine(asset);
        if (line.Result != LineResult.Pending)
            throw new DomainRuleException($"Tài sản {asset.Code} đã được xử lý khi nhận.");
        line.Result = LineResult.Discrepancy;
        line.Note = note.Trim();
    }

    /// <summary>
    /// Hoàn tất phiếu. Tài sản đã nhận chuyển sang chi nhánh nhận;
    /// tài sản chênh lệch quay về chi nhánh gửi để xử lý riêng.
    /// </summary>
    public void Complete(DateOnly date)
    {
        RequireStatus(TransferStatus.AwaitingReceipt);
        if (_lines.Any(l => l.Result == LineResult.Pending))
            throw new DomainRuleException("Còn tài sản chưa được quét khi nhận.");

        foreach (var line in _lines)
        {
            if (line.Result == LineResult.Received)
            {
                // Đổi người sử dụng giữ nguyên phòng ban; các loại khác dùng phòng ban đích.
                var departmentId = Kind == TransferKind.CustodianChange
                    ? line.Asset.DepartmentId
                    : ToDepartmentId;
                line.Asset.CompleteMove(Id, ToBranchId, departmentId);
            }
            else
                line.Asset.ReturnToOrigin(Id);
        }

        CompletedOn = date;
        Status = TransferStatus.Completed;
    }

    // ---------- Điều chuyển nội bộ ----------

    /// <summary>
    /// Phiếu thông báo điều chuyển nội bộ: kế toán lập phiếu, thêm tài sản, rồi thông báo.
    /// Thông báo là hoàn tất ngay: tài sản đổi sang phòng đích, không qua xuất kho và nhận hàng.
    /// </summary>
    public void Announce(DateOnly date)
    {
        if (Kind != TransferKind.Internal)
            throw new DomainRuleException("Chỉ phiếu điều chuyển nội bộ mới thông báo và hoàn tất ngay.");
        if (Status is not (TransferStatus.Draft or TransferStatus.AwaitingDispatch))
            throw new DomainRuleException("Phiếu đã thông báo hoặc đã hủy.");
        if (_lines.Count == 0)
            throw new DomainRuleException("Phiếu chưa có tài sản nào.");
        if (ToDepartmentId is not { } target)
            throw new DomainRuleException("Điều chuyển nội bộ phải chọn tầng/phòng đích.");
        var same = _lines.FirstOrDefault(l => l.FromDepartmentId == target);
        if (same is not null)
            throw new DomainRuleException($"Tài sản {same.Asset.Code} đã ở phòng đích, hãy bỏ khỏi phiếu.");

        foreach (var line in _lines)
        {
            line.Asset.CompleteInternalMove(Id, target);
            line.Result = LineResult.Received;
        }
        CompletedOn = date;
        Status = TransferStatus.Completed;
    }

    // ---------- Tiện ích ----------

    private TransferLine FindLine(Asset asset) =>
        _lines.FirstOrDefault(l => l.Asset.Id == asset.Id)
        ?? throw new DomainRuleException($"Tài sản {asset.Code} không có trong phiếu này.");

    private void RequireStatus(TransferStatus expected)
    {
        if (Status != expected)
            throw new DomainRuleException($"Thao tác không hợp lệ khi phiếu đang ở trạng thái {Status}.");
    }
}
