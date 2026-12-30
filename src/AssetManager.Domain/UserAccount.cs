using AssetManager.Domain.Security;

namespace AssetManager.Domain;

/// <summary>Vai trò theo mục 5 của đặc tả.</summary>
public enum UserRole
{
    /// <summary>
    /// Kế toán: quản lý toàn bộ phần mềm (tài khoản, cấu hình, chi nhánh, nghiệp vụ tài sản, nhật ký).
    /// Số kế toán hoạt động tối thiểu luôn lớn hơn 0.
    /// </summary>
    Accountant,

    /// <summary>Giám đốc/Kiểm soát: xem toàn bộ, chỉ đọc, không duyệt điều chuyển.</summary>
    Director,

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
    private string _provinceIdsCsv = string.Empty;

    /// <summary>Null: tài khoản cũ, dùng quyền mặc định theo vai trò. Chuỗi rỗng: không có quyền thao tác.</summary>
    private string? _permissionsCsv;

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

    /// <summary>Các tỉnh được giao: thấy mọi chi nhánh thuộc tỉnh đó, kể cả chi nhánh tạo sau.</summary>
    public IReadOnlyList<Guid> ProvinceIds => _provinceIdsCsv.Length == 0
        ? Array.Empty<Guid>()
        : _provinceIdsCsv.Split(',').Select(Guid.Parse).ToList();

    /// <summary>Kế toán trưởng: kế toán có phạm vi toàn bộ, quản trị tài khoản, đơn vị, bản quyền.</summary>
    public bool IsChiefAccountant => Role == UserRole.Accountant && AllBranches;

    /// <summary>Quyền thao tác hiệu lực. Kế toán trưởng luôn đủ quyền; giám đốc chỉ xem.</summary>
    public IReadOnlyList<string> Permissions
    {
        get
        {
            if (IsChiefAccountant) return Domain.Permissions.All.Select(p => p.Code).ToList();
            if (Role == UserRole.Director) return Array.Empty<string>();
            if (_permissionsCsv is null) return Domain.Permissions.DefaultFor(Role);
            return _permissionsCsv.Length == 0 ? Array.Empty<string>() : _permissionsCsv.Split(',');
        }
    }

    public bool HasPermission(string code) => Permissions.Contains(code);

    /// <summary>Chọn quyền thao tác. Giám đốc chỉ xem nên không nhận quyền nào.</summary>
    public void SetPermissions(IEnumerable<string> codes)
    {
        var list = codes.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct().ToList();
        var unknown = list.FirstOrDefault(c => !Domain.Permissions.IsKnown(c));
        if (unknown is not null)
            throw new DomainRuleException($"Quyền không hợp lệ: {unknown}.");
        if (Role == UserRole.Director && list.Count > 0)
            throw new DomainRuleException("Giám đốc chỉ xem, không nhận quyền thao tác.");
        _permissionsCsv = string.Join(",", Domain.Permissions.All.Select(p => p.Code).Where(list.Contains));
    }

    /// <summary>Kiểm tra theo danh sách chi nhánh được giao trực tiếp (không tính tỉnh).</summary>
    public bool CanAccessBranch(Guid branchId) => AllBranches || BranchIds.Contains(branchId);

    /// <summary>Gán vai trò và phạm vi chi nhánh. Giám đốc luôn có phạm vi toàn bộ.</summary>
    public void GrantAccess(UserRole role, bool allBranches, IReadOnlyCollection<Guid> branchIds) =>
        GrantAccess(role, allBranches, branchIds, Array.Empty<Guid>());

    /// <summary>Gán vai trò và phạm vi theo tỉnh và/hoặc chi nhánh. Giám đốc luôn có phạm vi toàn bộ.</summary>
    public void GrantAccess(UserRole role, bool allBranches, IReadOnlyCollection<Guid> branchIds, IReadOnlyCollection<Guid> provinceIds)
    {
        var all = role == UserRole.Director || allBranches;
        if (!all && branchIds.Count == 0 && provinceIds.Count == 0)
            throw new DomainRuleException("Phải chọn ít nhất một tỉnh, một chi nhánh, hoặc cấp quyền toàn bộ.");

        Role = role;
        AllBranches = all;
        _branchIdsCsv = all ? string.Empty : string.Join(",", branchIds.Distinct());
        _provinceIdsCsv = all ? string.Empty : string.Join(",", provinceIds.Distinct());
    }

    /// <summary>Email nhận mã OTP đặt lại mật khẩu. Để trống là xóa email.</summary>
    public void ChangeEmail(string? email)
    {
        var value = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (value is not null && (value.Length > 200 || !System.Text.RegularExpressions.Regex.IsMatch(value, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")))
            throw new DomainRuleException("Email không đúng định dạng, ví dụ ketoan@congty.vn.");
        Email = value;
    }

    /// <summary>Cấp mã khôi phục lần đầu (tài khoản mặc định chưa có mã).</summary>
    public void SetRecoveryKey(string recoveryKeyHash) => RecoveryKeyHash = recoveryKeyHash;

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
