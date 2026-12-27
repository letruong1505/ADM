using System.Text.RegularExpressions;
using AssetManager.Api.Auth;
using AssetManager.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Endpoints;

/// <summary>
/// Mã thiết bị dạng NHÓM-NĂM-SỐ, ví dụ AT-26-00015. Không chứa tỉnh hay chi nhánh,
/// để khi điều chuyển không phải in lại tem.
/// </summary>
public static partial class AssetCodes
{
    /// <summary>Nhóm thiết bị gợi ý cho Bar, KTV: mã và tên.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> Categories = new[]
    {
        ("AT", "Âm thanh"), ("HA", "Hình ảnh"), ("AS", "Ánh sáng sân khấu"), ("DL", "Điện lạnh"),
        ("NT", "Nội thất"), ("QB", "Đồ dùng quầy bar"), ("PC", "Phòng cháy chữa cháy"),
        ("IT", "CNTT và camera"), ("DI", "Điện"), ("KH", "Khác")
    };

    [GeneratedRegex("^[A-Z]{2,4}$")]
    private static partial Regex CategoryRegex();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{0,39}$")]
    private static partial Regex ManualRegex();

    public static string? NormalizeCategory(string? category)
    {
        if (string.IsNullOrWhiteSpace(category)) return null;
        var c = category.Trim().ToUpperInvariant();
        return CategoryRegex().IsMatch(c) ? c : null;
    }

    public static bool IsValidManual(string code) => ManualRegex().IsMatch(code);

    public static async Task<string> NextAsync(AppDbContext db, string category, int year)
    {
        var prefix = $"{category}-{year % 100:00}-";
        var existing = await db.Assets.Where(a => a.Code.StartsWith(prefix)).Select(a => a.Code).ToListAsync();
        var max = existing
            .Select(c => int.TryParse(c[prefix.Length..], out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max();
        return $"{prefix}{max + 1:00000}";
    }
}

internal static class Validation
{
    public static IResult? CheckSuppliers(AppDbContext db, AssetDetails d)
    {
        if (d.SupplierId is { } s && !db.Suppliers.Any(x => x.Id == s))
            return Responses.Error(422, "Nhà cung cấp không tồn tại.");
        if (d.WarrantySupplierId is { } w && !db.Suppliers.Any(x => x.Id == w))
            return Responses.Error(422, "Đơn vị bảo hành không tồn tại.");
        return null;
    }
}
