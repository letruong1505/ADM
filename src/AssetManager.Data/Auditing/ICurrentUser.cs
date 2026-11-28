namespace AssetManager.Data.Auditing;

/// <summary>Người dùng đang thao tác, dùng để ghi vào nhật ký kiểm toán.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
}

internal sealed class NullCurrentUser : ICurrentUser
{
    public static readonly NullCurrentUser Instance = new();
    public Guid? UserId => null;
}
