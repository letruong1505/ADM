using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;
using AssetManager.Domain;

namespace AssetManager.Api.Auth;

/// <summary>
/// Phạm vi chi nhánh của người dùng hiện tại. Null nghĩa là toàn bộ chi nhánh.
/// Kết quả được đưa vào mệnh đề WHERE của truy vấn, không chỉ ẩn trên giao diện.
/// </summary>
public sealed class BranchScopeService(IUserRepository users, ICurrentUser currentUser, AssetManager.Data.AppDbContext db)
{
    private IReadOnlyCollection<Guid>? _cached;
    private bool _loaded;

    /// <summary>Chi nhánh được giao trực tiếp cộng mọi chi nhánh thuộc các tỉnh được giao.</summary>
    public async Task<IReadOnlyCollection<Guid>?> ScopeAsync(CancellationToken ct = default)
    {
        if (_loaded) return _cached;
        var user = await CurrentUserAsync(ct);
        if (user.AllBranches)
        {
            _cached = null;
        }
        else
        {
            var set = new HashSet<Guid>(user.BranchIds);
            var provinces = user.ProvinceIds;
            if (provinces.Count > 0)
            {
                var inProvinces = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                    db.Branches.Where(b => b.ProvinceId != null && provinces.Contains(b.ProvinceId.Value)).Select(b => b.Id), ct);
                set.UnionWith(inProvinces);
            }
            _cached = set;
        }
        _loaded = true;
        return _cached;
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
