using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;
using AssetManager.Domain;

namespace AssetManager.Api.Auth;

/// <summary>
/// Phạm vi chi nhánh của người dùng hiện tại. Null nghĩa là toàn bộ chi nhánh.
/// Kết quả được đưa vào mệnh đề WHERE của truy vấn, không chỉ ẩn trên giao diện.
/// </summary>
public sealed class BranchScopeService(IUserRepository users, ICurrentUser currentUser)
{
    public async Task<IReadOnlyCollection<Guid>?> ScopeAsync(CancellationToken ct = default)
    {
        var user = await CurrentUserAsync(ct);
        return user.AllBranches ? null : user.BranchIds;
    }

    public async Task<UserAccount> CurrentUserAsync(CancellationToken ct = default)
    {
        var id = currentUser.UserId ?? throw new UnauthorizedAccessException();
        return await users.GetByIdAsync(id, ct) ?? throw new UnauthorizedAccessException();
    }
}

public static class Scope
{
    /// <summary>Kiểm tra một trong các chi nhánh nằm trong phạm vi. Phạm vi null cho phép tất cả.</summary>
    public static bool Allows(IReadOnlyCollection<Guid>? scope, params Guid[] branchIds) =>
        scope is null || branchIds.Any(id => scope.Contains(id));
}
