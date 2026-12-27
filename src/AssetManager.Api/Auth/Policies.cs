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
    public const string AssetWrite = "AssetWrite";
    public const string BranchRead = "BranchRead";

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(PasswordChangeAllowed, p => p.RequireAuthenticatedUser());
        // Kế toán quản lý toàn bộ phần mềm, nên quyền quản trị thuộc vai trò Kế toán.
        // Quản trị (tài khoản, đơn vị, cài đặt, bản quyền): kế toán có phạm vi toàn bộ (kế toán trưởng).
        options.AddPolicy(Admin, p => Operational(p, UserRole.Accountant)
            .RequireClaim(SessionAuthenticationHandler.AllBranchesClaim, "true"));
        options.AddPolicy(AssetWrite, p => Operational(p, UserRole.Accountant));
        options.AddPolicy(BranchRead, p => Operational(p,
            UserRole.Accountant, UserRole.Director, UserRole.BranchManager, UserRole.InventoryCounter));
    }

    private static AuthorizationPolicyBuilder Operational(AuthorizationPolicyBuilder p, params UserRole[] roles) =>
        p.RequireAuthenticatedUser()
         .RequireAssertion(c => c.User.FindFirst(SessionAuthenticationHandler.MustChangeClaim)?.Value != "true")
         .RequireRole(roles.Select(r => r.ToString()).ToArray());
}
