using System.Globalization;
using AssetManager.Api.Auth;
using AssetManager.Data;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Endpoints;

/// <summary>Ngưỡng cảnh báo lưu trong bảng Settings, có giá trị mặc định.</summary>
public sealed record AlertSettings(int DepreciationWarnMonths, int WarrantyWarnDays, int TransferOverdueDays, decimal FixedAssetThreshold)
{
    public static readonly AlertSettings Default = new(3, 30, 5, 30_000_000m);

    public static async Task<AlertSettings> LoadAsync(AppDbContext db)
    {
        var map = await db.Settings.Where(s => s.Key.StartsWith("alert.")).ToDictionaryAsync(s => s.Key, s => s.Value);
        int I(string k, int d) => map.TryGetValue(k, out var v) && int.TryParse(v, out var n) ? n : d;
        decimal D(string k, decimal d) => map.TryGetValue(k, out var v) && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : d;
        return new AlertSettings(
            I("alert.depreciationWarnMonths", Default.DepreciationWarnMonths),
            I("alert.warrantyWarnDays", Default.WarrantyWarnDays),
            I("alert.transferOverdueDays", Default.TransferOverdueDays),
            D("alert.fixedAssetThreshold", Default.FixedAssetThreshold));
    }

    public async Task SaveAsync(AppDbContext db)
    {
        await Set(db, "alert.depreciationWarnMonths", DepreciationWarnMonths.ToString(CultureInfo.InvariantCulture));
        await Set(db, "alert.warrantyWarnDays", WarrantyWarnDays.ToString(CultureInfo.InvariantCulture));
        await Set(db, "alert.transferOverdueDays", TransferOverdueDays.ToString(CultureInfo.InvariantCulture));
        await Set(db, "alert.fixedAssetThreshold", FixedAssetThreshold.ToString(CultureInfo.InvariantCulture));
        await db.SaveChangesAsync();
    }

    private static async Task Set(AppDbContext db, string key, string value)
    {
        var row = await db.Settings.FindAsync(key);
        if (row is null) db.Settings.Add(new AppSetting(key, value));
        else row.Value = value;
    }
}

public static class AlertEndpoints
{
    public static void MapAlertEndpoints(this WebApplication app)
    {
        // Cảnh báo trong phạm vi người dùng: hết/sắp hết khấu hao, sắp hết bảo hành, phiếu chuyển quá hạn.
        app.MapGet("/api/alerts", async (BranchScopeService scope, AppDbContext db) =>
        {
            var s = await scope.ScopeAsync();
            var settings = await AlertSettings.LoadAsync(db);
            var today = DateOnly.FromDateTime(DateTime.Now);
            var assets = await db.Assets
                .Where(a => a.Status != AssetStatus.Disposed && a.Status != AssetStatus.Sold)
                .Where(a => s == null || s.Contains(a.CurrentBranchId) || s.Contains(a.OwnerBranchId))
                .ToListAsync();
            var transfers = await db.Transfers
                .Where(t => t.Status == TransferStatus.InTransit || t.Status == TransferStatus.AwaitingReceipt)
                .Where(t => s == null || s.Contains(t.FromBranchId) || s.Contains(t.ToBranchId))
                .ToListAsync();
            return Results.Ok(Alerts.Build(assets, transfers, settings, today));
        }).RequireAuthorization(Policies.BranchRead);

        app.MapGet("/api/settings/alerts", async (AppDbContext db) => Results.Ok(await AlertSettings.LoadAsync(db)))
            .RequireAuthorization(Policies.BranchRead);

        app.MapPut("/api/admin/settings/alerts", async (AlertSettingsRequest req, AppDbContext db) =>
        {
            if (req.DepreciationWarnMonths is < 0 or > 60 || req.WarrantyWarnDays is < 0 or > 365 || req.TransferOverdueDays is < 1 or > 90 || req.FixedAssetThreshold <= 0)
                return Responses.Error(422, "Giá trị cài đặt ngoài khoảng cho phép.");
            var settings = new AlertSettings(req.DepreciationWarnMonths, req.WarrantyWarnDays, req.TransferOverdueDays, req.FixedAssetThreshold);
            await settings.SaveAsync(db);
            return Results.Ok(settings);
        }).RequireAuthorization(Policies.Admin);
    }
}

public static class Alerts
{
    public sealed record Alert(string Kind, int Severity, Guid? AssetId, Guid? TransferId, string Code, string Name, Guid BranchId, DateOnly Date, string Message);

    public static IReadOnlyList<Alert> Build(IEnumerable<Asset> assets, IEnumerable<TransferOrder> transfers, AlertSettings settings, DateOnly today)
    {
        var list = new List<Alert>();
        foreach (var a in assets)
        {
            var end = a.DepreciationEnd;
            var what = a.AccountingKind == AccountingKind.Tool ? "phân bổ" : "khấu hao";
            if (end < today)
            {
                list.Add(new Alert("DepreciationEnded", 1, a.Id, null, a.Code, a.Name, a.CurrentBranchId, end,
                    $"Đã hết {what} từ {Fmt(end)} nhưng vẫn còn trong sổ. Cân nhắc thay thế hoặc thanh lý."));
            }
            else if (settings.DepreciationWarnMonths > 0 && end <= today.AddMonths(settings.DepreciationWarnMonths))
            {
                list.Add(new Alert("DepreciationEnding", 2, a.Id, null, a.Code, a.Name, a.CurrentBranchId, end,
                    $"Sắp hết {what}: ngày {Fmt(end)} ({end.DayNumber - today.DayNumber} ngày nữa)."));
            }

            if (a.WarrantyEnd is { } w && w >= today && settings.WarrantyWarnDays > 0 && w <= today.AddDays(settings.WarrantyWarnDays))
            {
                list.Add(new Alert("WarrantyEnding", 3, a.Id, null, a.Code, a.Name, a.CurrentBranchId, w,
                    $"Sắp hết bảo hành: ngày {Fmt(w)} ({w.DayNumber - today.DayNumber} ngày nữa). Kiểm tra thiết bị trước khi hết hạn."));
            }
        }

        foreach (var t in transfers)
        {
            if (t.DispatchedOn is { } d && d.AddDays(settings.TransferOverdueDays) < today)
            {
                list.Add(new Alert("TransferOverdue", 2, null, t.Id, t.Number, "Phiếu điều chuyển", t.ToBranchId, d,
                    $"Phiếu xuất ngày {Fmt(d)}, đã quá {settings.TransferOverdueDays} ngày chưa nhận xong."));
            }
        }

        return list.OrderBy(x => x.Severity).ThenBy(x => x.Date).ToList();
    }

    private static string Fmt(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
