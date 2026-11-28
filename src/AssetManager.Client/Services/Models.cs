namespace AssetManager.Client.Services;

/// <summary>Một mục trong hộp chọn: giá trị gửi lên API và chữ hiển thị.</summary>
public sealed record Item<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

public sealed record AssetRow(Guid Id, string Code, string Name, string Branch, string Status, string Cost);

public sealed record TransferRow(Guid Id, string Number, string Kind, string Status, string From, string To, string Reason, string Effective);

public sealed record LineRow(Guid AssetId, string Code, string Result, string Note);

public sealed record NoteRow(Guid Id, string Time, string Message, string ReadText, bool IsRead);
