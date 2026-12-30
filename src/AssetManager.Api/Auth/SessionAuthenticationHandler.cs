using System.Security.Claims;
using System.Text.Encodings.Web;
using AssetManager.Data.Repositories;
using AssetManager.Domain.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AssetManager.Api.Auth;

/// <summary>
/// Xác thực bằng token phiên trong header "Authorization: Bearer ...".
/// Mỗi yêu cầu kiểm tra phiên còn hiệu lực, tài khoản còn hoạt động và cập nhật thời gian hoạt động.
/// </summary>
public sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ISessionRepository sessions,
    IUserRepository users,
    IUnitOfWork unitOfWork)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Session";
    public const string MustChangeClaim = "must_change_password";
    public const string AllBranchesClaim = "all_branches";
    public const string PermissionClaim = "perm";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var header))
            return AuthenticateResult.NoResult();

        var value = header.ToString();
        if (!value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        var token = value["Bearer ".Length..].Trim();
        var now = DateTimeOffset.UtcNow;

        var session = await sessions.GetByTokenHashAsync(SessionToken.Hash(token));
        if (session is null || !session.IsActiveAt(now))
            return AuthenticateResult.Fail("Phiên đăng nhập không hợp lệ hoặc đã hết hạn do không hoạt động.");

        var user = await users.GetByIdAsync(session.UserId);
        if (user is null || !user.IsActive)
            return AuthenticateResult.Fail("Tài khoản không còn hoạt động.");

        session.Touch(now);
        await unitOfWork.SaveChangesAsync();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(MustChangeClaim, user.MustChangePassword ? "true" : "false"),
            new(AllBranchesClaim, user.AllBranches ? "true" : "false")
        };
        claims.AddRange(user.Permissions.Select(p => new Claim(PermissionClaim, p)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }
}
