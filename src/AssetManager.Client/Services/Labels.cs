namespace AssetManager.Client.Services;

/// <summary>Nhãn tiếng Việt cho các giá trị enum gửi qua API.</summary>
public static class Labels
{
    public static string Role(string role) => role switch
    {
        "Accountant" => "Kế toán",
        "Director" => "Giám đốc",
        "BranchManager" => "Quản lý chi nhánh",
        "InventoryCounter" => "Nhân viên kiểm kê",
        _ => role
    };

    public static string AssetStatus(string status) => status switch
    {
        "InUse" => "Đang dùng",
        "InStock" => "Trong kho",
        "Repair" => "Đang sửa",
        "PendingDisposal" => "Chờ thanh lý",
        "InTransit" => "Đang chuyển",
        "Disposed" => "Đã thanh lý",
        "Sold" => "Đã nhượng bán",
        _ => status
    };

    public static string TransferKind(string kind) => kind switch
    {
        "Internal" => "Nội bộ chi nhánh",
        "CrossBranch" => "Liên chi nhánh",
        "CustodianChange" => "Đổi người sử dụng",
        _ => kind
    };

    public static string TransferStatus(string status) => status switch
    {
        "Draft" => "Nháp",
        "AwaitingDispatch" => "Chờ xuất kho",
        "InTransit" => "Đang vận chuyển",
        "AwaitingReceipt" => "Chờ nhận",
        "Completed" => "Hoàn tất",
        "Cancelled" => "Đã hủy",
        _ => status
    };

    public static string LineResult(string result) => result switch
    {
        "Pending" => "Chờ",
        "Received" => "Đã nhận",
        "Discrepancy" => "Chênh lệch",
        _ => result
    };

    public static string Date(DateOnly? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? string.Empty;

    public static string LocationKind(string kind) => kind switch
    {
        "Floor" => "Tầng/khu",
        "Room" => "Phòng hát",
        "Storage" => "Kho",
        "Bar" => "Quầy bar",
        "Office" => "Văn phòng",
        "Other" => "Khác",
        _ => kind
    };

    public static string AlertKind(string kind) => kind switch
    {
        "DepreciationEnded" => "Đã hết khấu hao",
        "DepreciationEnding" => "Sắp hết khấu hao",
        "WarrantyEnding" => "Sắp hết bảo hành",
        "TransferOverdue" => "Phiếu chuyển quá hạn",
        _ => kind
    };

    /// <summary>Chuyển thời điểm UTC sang giờ địa phương để hiển thị.</summary>
    public static string LocalTime(string utcText) =>
        DateTimeOffset.TryParse(utcText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
            : utcText;
}
