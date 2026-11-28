using AssetManager.Domain.Security;

namespace AssetManager.Domain;

public enum UserRole
{
    Admin,
    Accountant,
    Viewer
}

/// <summary>
/// Tài khoản người dùng. Mật khẩu và mã khôi phục chỉ lưu dưới dạng băm.
/// Khóa tạm thời theo <see cref="LockoutPolicy"/>.
/// </summary>
public sealed class UserAccount
{
    private UserAccount()
    {
        Username = string.Empty;
        FullName = string.Empty;
        PasswordHash = string.Empty;
        RecoveryKeyHash = string.Empty;
    }

    public UserAccount(string username, string fullName, UserRole role, string passwordHash, string recoveryKeyHash)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new DomainRuleException("Tên đăng nhập không được để trống.");
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainRuleException("Họ tên không được để trống.");

        Id = Guid.NewGuid();
        Username = username.Trim().ToLowerInvariant();
        FullName = fullName.Trim();
        Role = role;
        PasswordHash = passwordHash;
        RecoveryKeyHash = recoveryKeyHash;
    }

    public Guid Id { get; }
    public string Username { get; }
    public string FullName { get; }
    public UserRole Role { get; }
    public bool IsActive { get; private set; } = true;
    public string PasswordHash { get; private set; }
    public string RecoveryKeyHash { get; private set; }
    public int FailedLoginCount { get; private set; }
    public DateTimeOffset? LockedUntilUtc { get; private set; }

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

    /// <summary>Đổi mật khẩu sau khi đã xác thực bằng mật khẩu cũ hoặc mã khôi phục.</summary>
    public void ChangePassword(string newPasswordHash)
    {
        PasswordHash = newPasswordHash;
        RecordSuccessfulLogin();
    }

    /// <summary>Đặt lại mật khẩu bằng mã khôi phục và cấp mã khôi phục mới (mã cũ mất hiệu lực).</summary>
    public void ResetWithRecoveryKey(string newPasswordHash, string newRecoveryKeyHash)
    {
        PasswordHash = newPasswordHash;
        RecoveryKeyHash = newRecoveryKeyHash;
        RecordSuccessfulLogin();
    }

    public void Deactivate() => IsActive = false;
}
