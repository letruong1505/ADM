namespace AssetManager.Domain.Security;

/// <summary>Chính sách mật khẩu: tối thiểu 12 ký tự, đủ 4 nhóm ký tự.</summary>
public static class PasswordPolicy
{
    public const int MinLength = 12;

    /// <summary>Trả về danh sách tiêu chí chưa đạt. Danh sách rỗng nghĩa là mật khẩu hợp lệ.</summary>
    public static IReadOnlyList<string> Validate(string? password)
    {
        var errors = new List<string>();

        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
            errors.Add($"Ít nhất {MinLength} ký tự.");
        if (password is null || !password.Any(char.IsUpper))
            errors.Add("Có ít nhất một chữ hoa.");
        if (password is null || !password.Any(char.IsLower))
            errors.Add("Có ít nhất một chữ thường.");
        if (password is null || !password.Any(char.IsDigit))
            errors.Add("Có ít nhất một chữ số.");
        if (password is null || !password.Any(c => !char.IsLetterOrDigit(c)))
            errors.Add("Có ít nhất một ký tự đặc biệt.");

        return errors;
    }
}
