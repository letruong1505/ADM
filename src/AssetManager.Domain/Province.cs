namespace AssetManager.Domain;

/// <summary>Tỉnh/Vùng: cấp giữa công ty và chi nhánh. Kế toán tỉnh được giao theo cấp này.</summary>
public sealed class Province
{
    private Province()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Province(string code, string name)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainRuleException("Mã tỉnh không được để trống.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên tỉnh không được để trống.");

        Id = Guid.NewGuid();
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
    }

    public Guid Id { get; }
    public string Code { get; }
    public string Name { get; private set; }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên tỉnh không được để trống.");
        Name = name.Trim();
    }
}
