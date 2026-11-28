using System.Security.Claims;
using AssetManager.Data.Auditing;

namespace AssetManager.Api.Auth;

/// <summary>Người dùng của yêu cầu hiện tại, lấy từ claims. Dùng cho nhật ký kiểm toán.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? UserId
    {
        get
        {
            var value = accessor.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }
}
