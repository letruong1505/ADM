using System.Security.Cryptography;

namespace AssetManager.Domain.Security;

/// <summary>
/// Băm mật khẩu bằng PBKDF2-SHA256 với salt ngẫu nhiên.
/// Định dạng lưu trữ: v1$iterations$base64(salt)$base64(hash).
/// Mật khẩu và mã khôi phục không bao giờ được lưu dạng rõ.
/// </summary>
public static class PasswordHasher
{
    private const int Iterations = 600_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public static string Hash(string secret)
    {
        if (string.IsNullOrEmpty(secret))
            throw new ArgumentException("Chuỗi cần băm không được rỗng.", nameof(secret));

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(secret, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"v1${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    public static bool Verify(string secret, string stored)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(stored))
            return false;

        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "v1" || !int.TryParse(parts[1], out var iterations) || iterations <= 0)
            return false;

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expected = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(secret, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
