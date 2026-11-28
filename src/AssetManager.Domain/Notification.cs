namespace AssetManager.Domain;

/// <summary>Thông báo trong ứng dụng gửi tới một người dùng, ví dụ khi tài khoản kế toán được khôi phục.</summary>
public sealed class Notification
{
    private Notification()
    {
        Message = string.Empty;
    }

    public Notification(Guid recipientUserId, string message, DateTimeOffset createdAtUtc)
    {
        if (string.IsNullOrWhiteSpace(message))
            throw new DomainRuleException("Nội dung thông báo không được để trống.");

        Id = Guid.NewGuid();
        RecipientUserId = recipientUserId;
        Message = message.Trim();
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid RecipientUserId { get; private set; }
    public string Message { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ReadAtUtc { get; private set; }

    public void MarkRead(DateTimeOffset now) => ReadAtUtc ??= now;
}
