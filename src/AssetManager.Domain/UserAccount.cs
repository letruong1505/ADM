using AssetManager.Domain.Security;

namespace AssetManager.Domain;

/// <summary>Vai trò theo mục 5 của đặc tả.</summary>
public enum UserRole
{
    /// <summary>Quản trị hệ thống: cấu hình và tài khoản. Không dùng cho nghiệp vụ hằng ngày.</summary>
    Admin,

    /// <summary>Giám đốc/Kiểm soát: xem toàn bộ, chỉ đọc, không duyệt điều chuyển.</summary>
    Director,

    /// <summary>Kế toán tài sản: lập và xử lý điều chuyển, ghi tăng/giảm, khấu hao.</summary>
    Accountant,

    /// <summary>Quản lý chi nhánh: duyệt kiểm kê, xem báo cáo chi nhánh.</summary>
    BranchManager,

    /// <summary>Nhân viên kiểm kê: quét mã trong đợt được giao, không sửa số sách.</summary>
    InventoryCounter
}

/// <summary>
/// Tài khoản người dùng. Mật khẩu và mã khôi phục chỉ lưu dưới dạng băm.
/// Khóa tạm thời theo <see cref="LockoutPolicy"/>.
/// </summary>
public sealed class UserAccount
{
    private string _branchIdsCsv = string.Empty;

    private UserAccount()
    {
        Username = string.Empty;
        FullName = string.Empty;
        PasswordHash = string.Empty;
        RecoveryKeyHash = string.Empty;
    }

    public UserAccount(string username, string fullName, string? email, UserRole role, string passwordHash, string recoveryKeyHash)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new DomainRuleException("Tên đăng nhập không được để trống.");
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainRuleException("Họ tên không được để trống.");

        Id = Guid.NewGuid();
        Username = username.Trim().ToLowerInvariant();
        FullName = fullName.Trim();
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        Role = role;
        PasswordHash = passwordHash;
        RecoveryKeyHash = recoveryKeyHash;
    }

    public Guid Id { get; }
    public string Username { get; }
    public string FullName { get; }
    public string? Email { get; private set; }
    public UserRole Role { get; private set; }

    /// <summary>true: thấy toàn bộ chi nhánh. false: chỉ thấy các chi nhánh trong <see cref="BranchIds"/>.</summary>
    public bool AllBranches { get; private set; }
    public bool IsActive { get; private set; } = true;
    public bool MustChangePassword { get; private set; }
    public string PasswordHash { get; private set; }
    public string RecoveryKeyHash { get; private set; }
    public int FailedLoginCount { get; private set; }
    public DateTimeOffset? LockedUntilUtc { get; private set; }

    public IReadOnlyList<Guid> BranchIds => _branchIdsCsv.Length == 0
        ? Array.Empty<Guid>()
        : _branchIdsCsv.Split(',').Select(Guid.Parse).ToList();

    public bool CanAccessBranch(Guid branchId) => AllBranches || BranchIds.Contains(branchId);

    /// <summary>Gán vai trò và phạm vi chi nhánh. Quản trị viên và giám đốc luôn có phạm vi toàn bộ.</summary>
    public void GrantAccess(UserRole role, bool allBranches, IReadOnlyCollection<Guid> branchIds)
    {
        var all = role is UserRole.Admin or UserRole.Director || allBranches;
        if (!all && branchIds.Count == 0)
            throw new DomainRuleException("Phải chọn ít nhất một chi nhánh hoặc cấp quyền toàn bộ chi nhánh.");

        Role = role;
        AllBranches = all;
        _branchIdsCsv = all ? string.Empty : string.Join(",", branchIds.Distinct());
    }

    /// <summary>Đặt mật khẩu tạm thời: người dùng phải đổi ngay ở lần đăng nhập kế tiếp.</summary>
    public void SetTemporaryPassword(string passwordHash)
    {
        PasswordHash = passwordHash;
        MustChangePassword = true;
        FailedLoginCount = 0;
        LockedUntilUtc = null;
    }

    public bool IsLockedAt(DateTimeOffset now) => LockedUntilUtc is { } until && now < until;

    public void RecordFailedLogin(DateTimeOffset now)
    {
        FailedLoginCount++;
        if (LockoutPolicy.LockoutFor(FailedLoginCount) is { } duration)
            LockedUntilUtc = now + duration;
    }

    public void RecordSuccessfulLogin()
    {
        FailedLoginCount = 0;
        LockedUntilUtc = null;
    }

    /// <summary>Đổi mật khẩu sau khi đã xác thực mật khẩu hiện tại.</summary>
    public void ChangePassword(string newPasswordHash)
    {
        PasswordHash = newPasswordHash;
        MustChangePassword = false;
        RecordSuccessfulLogin();
    }

    /// <summary>Đặt lại mật khẩu bằng mã khôi phục và cấp mã khôi phục mới (mã cũ mất hiệu lực).</summary>
    public void ResetWithRecoveryKey(string newPasswordHash, string newRecoveryKeyHash)
    {
        PasswordHash = newPasswordHash;
        RecoveryKeyHash = newRecoveryKeyHash;
        MustChangePassword = false;
        RecordSuccessfulLogin();
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;
}
