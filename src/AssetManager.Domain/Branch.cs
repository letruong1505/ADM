namespace AssetManager.Domain;

/// <summary>Chi nhánh. Là đơn vị sở hữu tài sản và là phạm vi phân quyền chính.</summary>
public sealed class Branch
{
    private Branch()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Branch(string code, string name)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainRuleException("Mã chi nhánh không được để trống.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên chi nhánh không được để trống.");

        Id = Guid.NewGuid();
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
    }

    public Guid Id { get; }
    public string Code { get; }
    public string Name { get; }
}
