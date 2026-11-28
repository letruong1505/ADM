using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;
using AssetManager.Domain;
using AssetManager.Domain.Security;

namespace AssetManager.Api.Auth;

internal static class Responses
{
    public static IResult Error(int status, string message) =>
        Results.Json(new { error = message }, statusCode: status);

    public static string? ExtractToken(HttpContext ctx)
    {
        var header = ctx.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..].Trim()
            : null;
    }

    public static async Task<UserAccount?> CurrentUserAsync(ICurrentUser me, IUserRepository users) =>
        me.UserId is { } id ? await users.GetByIdAsync(id) : null;

    /// <summary>Trả về lỗi 422 nếu mật khẩu không đạt chính sách, ngược lại trả về null.</summary>
    public static IResult? CheckPassword(string password)
    {
        var failures = PasswordPolicy.Validate(password);
        return failures.Any() ? Error(422, string.Join(" ", failures)) : null;
    }
}
