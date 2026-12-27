namespace AssetManager.Domain;

/// <summary>Nhà cung cấp thiết bị hoặc đơn vị bảo hành, kèm thông tin liên hệ.</summary>
public sealed class Supplier
{
    private Supplier()
    {
        Name = string.Empty;
    }

    public Supplier(string name)
    {
        Id = Guid.NewGuid();
        Name = string.Empty;
        Update(name, null, null, null, null, null, null, null);
    }

    public Guid Id { get; }
    public string Name { get; private set; }
    public string? TaxCode { get; private set; }
    public string? Address { get; private set; }
    public string? ContactName { get; private set; }
    public string? Phone { get; private set; }
    public string? Zalo { get; private set; }
    public string? Email { get; private set; }
    public string? Note { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(string name, string? taxCode, string? address, string? contactName,
        string? phone, string? zalo, string? email, string? note)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên nhà cung cấp không được để trống.");
        Name = name.Trim();
        TaxCode = Clean(taxCode);
        Address = Clean(address);
        ContactName = Clean(contactName);
        Phone = Clean(phone);
        Zalo = Clean(zalo);
        Email = Clean(email);
        Note = Clean(note);
    }

    public void SetActive(bool active) => IsActive = active;

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
