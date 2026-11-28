using System.Security.Cryptography;
using System.Text;

namespace AssetManager.Domain.Security;

/// <summary>Token phiên ngẫu nhiên 256 bit. Server chỉ lưu SHA-256 của token.</summary>
public static class SessionToken
{
    public static string Generate() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
