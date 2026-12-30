namespace AssetManager.Domain;

/// <summary>
/// Quyền thao tác kế toán trưởng chọn khi tạo hoặc sửa tài khoản. Xem dữ liệu trong phạm vi thì luôn được;
/// quyền chỉ mở các thao tác ghi. Kế toán trưởng (kế toán có phạm vi toàn bộ) luôn có đủ quyền.
/// </summary>
public static class Permissions
{
    public const string Assets = "assets";
    public const string Transfers = "transfers";
    public const string Internal = "internal";
    public const string Suppliers = "suppliers";
    public const string Operations = "operations";

    /// <summary>Danh sách quyền theo thứ tự hiển thị, kèm mô tả tiếng Việt.</summary>
    public static readonly IReadOnlyList<(string Code, string Label)> All = new[]
    {
        (Assets, "Thêm, sửa thiết bị; in tem; gán và sắp xếp tầng/phòng"),
        (Transfers, "Lập và xử lý phiếu điều chuyển giữa các chi nhánh"),
        (Internal, "Lập phiếu điều chuyển nội bộ giữa các phòng trong chi nhánh"),
        (Suppliers, "Thêm, sửa nhà cung cấp"),
        (Operations, "Vận hành: ghi sửa chữa, thay linh kiện, bảo dưỡng, đổi mới")
    };

    public static bool IsKnown(string code) => All.Any(p => p.Code == code);

    /// <summary>Quyền mặc định của vai trò, dùng cho tài khoản tạo trước khi có tính năng chọn quyền.</summary>
    public static IReadOnlyList<string> DefaultFor(UserRole role) =>
        role == UserRole.Accountant ? All.Select(p => p.Code).ToList() : Array.Empty<string>();
}
