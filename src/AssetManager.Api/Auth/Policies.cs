using AssetManager.Domain;
using Microsoft.AspNetCore.Authorization;

namespace AssetManager.Api.Auth;

/// <summary>
/// Chính sách phân quyền theo vai trò. Người bị buộc đổi mật khẩu chỉ gọi được
/// các endpoint đổi mật khẩu.
/// </summary>
public static class Policies
{
    /// <summary>Đã đăng nhập, kể cả khi đang bị buộc đổi mật khẩu.</summary>
    public const string PasswordChangeAllowed = "PasswordChangeAllowed";

    public const string Admin = "Admin";
    /// <summary>Thêm, sửa thiết bị và tầng/phòng (quyền assets).</summary>
    public const string AssetWrite = "AssetWrite";
    public const string SupplierWrite = "SupplierWrite";
    public const string OperationsWrite = "OperationsWrite";
    /// <summary>Có quyền điều chuyển liên chi nhánh hoặc nội bộ; từng endpoint kiểm tra thêm theo loại phiếu.</summary>
    public const string TransferWrite = "TransferWrite";
    public const string BranchRead = "BranchRead";

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(PasswordChangeAllowed, p => p.RequireAuthenticatedUser());
        // Kế toán quản lý toàn bộ phần mềm, nên quyền quản trị thuộc vai trò Kế toán.
        // Quản trị (tài khoản, đơn vị, cài đặt, bản quyền): kế toán có phạm vi toàn bộ (kế toán trưởng).
        options.AddPolicy(Admin, p => Operational(p, UserRole.Accountant)
            .RequireClaim(SessionAuthenticationHandler.AllBranchesClaim, "true"));
        // Thao tác ghi theo quyền được chọn khi tạo tài khoản (giám đốc không có quyền nào).
        options.AddPolicy(AssetWrite, p => WithPermission(p, Permissions.Assets));
        options.AddPolicy(SupplierWrite, p => WithPermission(p, Permissions.Suppliers));
        options.AddPolicy(OperationsWrite, p => WithPermission(p, Permissions.Operations));
        options.AddPolicy(TransferWrite, p => WithPermission(p, Permissions.Transfers, Permissions.Internal));
        options.AddPolicy(BranchRead, p => Operational(p,
            UserRole.Accountant, UserRole.Director, UserRole.BranchManager, UserRole.InventoryCounter));
    }

    private static AuthorizationPolicyBuilder WithPermission(AuthorizationPolicyBuilder p, params string[] any) =>
        p.RequireAuthenticatedUser()
         .RequireAssertion(c => c.User.FindFirst(SessionAuthenticationHandler.MustChangeClaim)?.Value != "true")
         .RequireAssertion(c => any.Any(perm => c.User.HasClaim(SessionAuthenticationHandler.PermissionClaim, perm)));

    /// <summary>Quyền điều chuyển theo loại phiếu: nội bộ cần quyền internal, còn lại cần quyền transfers.</summary>
    public static bool CanHandleTransfer(System.Security.Claims.ClaimsPrincipal user, TransferKind kind) =>
        user.HasClaim(SessionAuthenticationHandler.PermissionClaim, kind == TransferKind.Internal ? Permissions.Internal : Permissions.Transfers);

    private static AuthorizationPolicyBuilder Operational(AuthorizationPolicyBuilder p, params UserRole[] roles) =>
        p.RequireAuthenticatedUser()
         .RequireAssertion(c => c.User.FindFirst(SessionAuthenticationHandler.MustChangeClaim)?.Value != "true")
         .RequireRole(roles.Select(r => r.ToString()).ToArray());
}
