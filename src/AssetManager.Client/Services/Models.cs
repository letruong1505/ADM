namespace AssetManager.Client.Services;

/// <summary>Một mục trong hộp chọn: giá trị gửi lên API và chữ hiển thị.</summary>
public sealed record Item<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

public sealed record AssetRow(Guid Id, string Code, string Name, string Branch, string Status, string Cost,
    string Category = "", string Location = "", string Serial = "", string WarrantyEnd = "", string DepreciationEnd = "",
    string NetBookValue = "", string Kind = "", int Quantity = 1, Guid BranchId = default, Guid? LocationId = null);

public sealed record SupplierRow(Guid Id, string Name, string TaxCode, string ContactName, string Phone, string Zalo, string Email, string Address, string Note, bool IsActive)
{
    public string ActiveText => IsActive ? "Đang giao dịch" : "Ngừng";
}

public sealed record AlertRow(string Kind, string Code, string Name, string Branch, string Date, string Message, Guid? AssetId);

public sealed record UserRow(Guid Id, string Username, string FullName, string Email, string Role, string Scope, string Status, bool IsActive, JsonElement Raw, string Permissions = "");

public sealed record TransferRow(Guid Id, string Number, string Kind, string Status, string From, string To, string Reason, string Effective);

public sealed record LineRow(Guid AssetId, string Code, string Result, string Note);

public sealed record NoteRow(Guid Id, string Time, string Message, string ReadText, bool IsRead);
