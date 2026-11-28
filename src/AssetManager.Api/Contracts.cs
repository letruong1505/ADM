using AssetManager.Domain;

namespace AssetManager.Api;

public sealed record SetupRequest(string FullName, string Username, string Email, string Password);
public sealed record LoginRequest(string Username, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record RecoverAdminRequest(string Username, string RecoveryKey, string NewPassword);
public sealed record CreateUserRequest(string FullName, string Username, string? Email, UserRole Role, bool AllBranches, List<Guid>? BranchIds, string TemporaryPassword);
public sealed record UpdateAccessRequest(UserRole Role, bool AllBranches, List<Guid>? BranchIds);
public sealed record TemporaryPasswordRequest(string TemporaryPassword);
public sealed record CreateBranchRequest(string Code, string Name);
public sealed record CreateDepartmentRequest(string Name);
public sealed record CreateAssetRequest(string Code, string Name, Guid OwnerBranchId, decimal Cost, int UsefulLifeMonths, DateOnly DepreciationStart);
public sealed record ChangeStatusRequest(AssetStatus Status);
public sealed record ChangeCustodianRequest(Guid? DepartmentId, Guid ManagerId, DateOnly EffectiveDate, string Reason, string? DocumentRef);
public sealed record CreateTransferRequest(string Number, TransferKind Kind, Guid FromBranchId, Guid ToBranchId, Guid? ToDepartmentId, string Reason, DateOnly EffectiveDate);
public sealed record AssetIdRequest(Guid AssetId);
public sealed record DiscrepancyRequest(Guid AssetId, string Note);
public sealed record DateRequest(DateOnly Date);

/// <summary>Chuyển đổi đối tượng miền sang dạng trả về cho client. Không trả về mã băm mật khẩu.</summary>
public static class Views
{
    public static object UserView(UserAccount u) => new
    {
        u.Id, u.Username, u.FullName, u.Email, u.Role, u.AllBranches,
        branchIds = u.BranchIds, u.IsActive, u.MustChangePassword
    };

    public static object AssetView(Asset a) => new
    {
        a.Id, a.Code, a.Name, a.OwnerBranchId, a.CurrentBranchId, a.DepartmentId, a.ManagerId,
        a.Status, a.ActiveTransferId, a.Cost, a.UsefulLifeMonths, a.DepreciationStart
    };

    public static object TransferView(TransferOrder t) => new
    {
        t.Id, t.Number, t.Kind, t.Status, t.FromBranchId, t.ToBranchId, t.ToDepartmentId,
        t.Reason, t.EffectiveDate, t.DispatchedOn, t.CompletedOn, t.CreatedBy,
        lines = t.Lines.Select(l => new { assetId = l.Asset.Id, assetCode = l.Asset.Code, result = l.Result, l.Note })
    };
}
