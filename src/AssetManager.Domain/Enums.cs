namespace AssetManager.Domain;

public enum AssetStatus
{
    InUse,
    InStock,
    Repair,
    PendingDisposal,
    InTransit,
    Disposed,
    Sold
}

public enum TransferKind
{
    /// <summary>Giữa các phòng ban trong cùng một chi nhánh.</summary>
    Internal,

    /// <summary>Từ chi nhánh A sang chi nhánh B.</summary>
    CrossBranch,

    /// <summary>Chỉ đổi người sử dụng, không đổi vị trí.</summary>
    CustodianChange
}

public enum TransferStatus
{
    Draft,
    AwaitingDispatch,
    InTransit,
    AwaitingReceipt,
    Completed,
    Cancelled
}

public enum LineResult
{
    Pending,
    Received,
    Discrepancy
}
