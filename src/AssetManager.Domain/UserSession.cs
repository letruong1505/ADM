namespace AssetManager.Domain;

/// <summary>
/// Phiên đăng nhập. Chỉ lưu bản băm của token. Phiên hết hiệu lực sau 15 phút không hoạt động
/// (mục 10.4 của đặc tả) hoặc khi bị thu hồi.
/// </summary>
public sealed class UserSession
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(15);

    private UserSession()
    {
        TokenHash = string.Empty;
    }

    public UserSession(Guid userId, string tokenHash, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        TokenHash = tokenHash;
        CreatedUtc = now;
        LastSeenUtc = now;
    }

    public Guid Id { get; }
    public Guid UserId { get; }
    public string TokenHash { get; }
    public DateTimeOffset CreatedUtc { get; }
    public DateTimeOffset LastSeenUtc { get; private set; }
    public DateTimeOffset? RevokedUtc { get; private set; }

    public bool IsActiveAt(DateTimeOffset now) => RevokedUtc is null && now - LastSeenUtc < IdleTimeout;

    public void Touch(DateTimeOffset now) => LastSeenUtc = now;

    public void Revoke(DateTimeOffset now) => RevokedUtc ??= now;
}
