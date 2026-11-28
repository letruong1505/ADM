using System.Security.Cryptography;

namespace AssetManager.Domain.Security;

/// <summary>
/// Mã khôi phục 16 ký tự dạng XXXX-XXXX-XXXX-XXXX. Bảng chữ cái bỏ 0, O, 1, I để tránh nhầm lẫn khi đọc.
/// Chỉ lưu bản băm; mã hiển thị một lần khi thiết lập và khi tạo mã mới.
/// </summary>
public static class RecoveryKey
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public const int Length = 16;

    public static string Generate()
    {
        var chars = new char[Length];
        for (var i = 0; i < Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];

        var s = new string(chars);
        return $"{s[0..4]}-{s[4..8]}-{s[8..12]}-{s[12..16]}";
    }

    /// <summary>Bỏ dấu gạch và khoảng trắng, chuyển chữ hoa, để người dùng nhập linh hoạt.</summary>
    public static string Normalize(string input) =>
        new(input.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    public static string Hash(string key) => PasswordHasher.Hash(Normalize(key));

    public static bool Verify(string input, string storedHash)
    {
        var normalized = Normalize(input ?? string.Empty);
        return normalized.Length == Length && PasswordHasher.Verify(normalized, storedHash);
    }
}
