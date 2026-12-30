using AssetManager.Domain;

namespace AssetManager.Api;

public sealed record SetupRequest(string FullName, string Username, string Email, string Password);
public sealed record LoginRequest(string Username, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record RecoverAdminRequest(string Username, string RecoveryKey, string NewPassword);
/// <summary>Permissions null (phần mềm bản cũ gửi lên): giữ quyền mặc định theo vai trò.</summary>
public sealed record CreateUserRequest(string FullName, string Username, string? Email, UserRole Role, bool AllBranches, List<Guid>? BranchIds, string TemporaryPassword, List<Guid>? ProvinceIds = null, List<string>? Permissions = null);
public sealed record UpdateAccessRequest(UserRole Role, bool AllBranches, List<Guid>? BranchIds, List<Guid>? ProvinceIds = null, List<string>? Permissions = null);
public sealed record TemporaryPasswordRequest(string TemporaryPassword);
public sealed record CreateBranchRequest(string Code, string Name, Guid? ProvinceId = null, string? Address = null, string? ManagerName = null);
public sealed record UpdateBranchRequest(string Name, Guid? ProvinceId, string? Address, string? ManagerName);
public sealed record CreateDepartmentRequest(string Name, LocationKind Kind = LocationKind.Room, Guid? ParentId = null);
public sealed record CreateProvinceRequest(string Code, string Name);
public sealed record SupplierRequest(string Name, string? TaxCode, string? Address, string? ContactName, string? Phone, string? Zalo, string? Email, string? Note, bool IsActive = true);
public sealed record AssetDetails(
    string? Category, AccountingKind AccountingKind, string? Model, string? SerialNumber, int Quantity,
    Guid? SupplierId, Guid? WarrantySupplierId, string? InvoiceNumber, DateOnly? PurchaseDate,
    int WarrantyMonths, DateOnly? WarrantyStart, string? Note);
/// <summary>Code để trống: máy chủ tự sinh mã dạng NHÓM-NĂM-SỐ, ví dụ AT-26-00015.</summary>
public sealed record CreateAssetRequest(string? Code, string Name, Guid OwnerBranchId, decimal Cost, int UsefulLifeMonths, DateOnly DepreciationStart,
    Guid? DepartmentId = null, AssetDetails? Details = null);
public sealed record PlaceAssetRequest(Guid? DepartmentId);
public sealed record AlertSettingsRequest(int DepreciationWarnMonths, int WarrantyWarnDays, int TransferOverdueDays, decimal FixedAssetThreshold);

public sealed record ChangeStatusRequest(AssetStatus Status);
public sealed record ChangeCustodianRequest(Guid? DepartmentId, Guid ManagerId, DateOnly EffectiveDate, string Reason, string? DocumentRef);
public sealed record CreateTransferRequest(string Number, TransferKind Kind, Guid FromBranchId, Guid ToBranchId, Guid? ToDepartmentId, string Reason, DateOnly EffectiveDate);
public sealed record AssetIdRequest(Guid AssetId);
public sealed record DiscrepancyRequest(Guid AssetId, string Note);
public sealed record DateRequest(DateOnly Date);
public sealed record CreateMaintenanceRequest(Guid AssetId, MaintenanceKind Kind, DateOnly StartDate, string Description, string? Parts,
    decimal Cost, Guid? SupplierId, bool UnderWarranty, string? InvoiceNumber, string? ReplacementCode, bool OutOfService,
    string? ReportedBy = null, string? Detail = null);
public sealed record CompleteMaintenanceRequest(DateOnly EndDate, string? Result, decimal? Cost);

/// <summary>Chuyển đổi đối tượng miền sang dạng trả về cho client. Không trả về mã băm mật khẩu.</summary>
public static class Views
{
    public static object UserView(UserAccount u) => new
    {
        u.Id, u.Username, u.FullName, u.Email, u.Role, u.AllBranches,
        branchIds = u.BranchIds, provinceIds = u.ProvinceIds, u.IsActive, u.MustChangePassword, permissions = u.Permissions
    };

    public static object AssetView(Asset a)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var months = a.MonthsElapsed(today);
        return new
        {
            a.Id, a.Code, a.Name, a.OwnerBranchId, a.CurrentBranchId, a.DepartmentId, a.ManagerId,
            a.Status, a.ActiveTransferId, a.Cost, a.UsefulLifeMonths, a.DepreciationStart,
            a.Category, a.AccountingKind, a.Model, a.SerialNumber, a.Quantity, a.SupplierId, a.WarrantySupplierId,
            a.InvoiceNumber, a.PurchaseDate, a.WarrantyMonths, a.WarrantyStart, a.WarrantyEnd, a.DepreciationEnd, a.Note,
            netBookValue = a.NetBookValue(months)
        };
    }

    public static object SupplierView(Supplier s) => new
    {
        s.Id, s.Name, s.TaxCode, s.Address, s.ContactName, s.Phone, s.Zalo, s.Email, s.Note, s.IsActive
    };

    public static object TransferView(TransferOrder t) => new
    {
        t.Id, t.Number, t.Kind, t.Status, t.FromBranchId, t.ToBranchId, t.ToDepartmentId,
        t.Reason, t.EffectiveDate, t.DispatchedOn, t.CompletedOn, t.CreatedBy,
        lines = t.Lines.Select(l => new { assetId = l.Asset.Id, assetCode = l.Asset.Code, assetName = l.Asset.Name, result = l.Result, l.Note, l.FromDepartmentId })
    };
}
