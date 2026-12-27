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
    public string Name { get; private set; }

    /// <summary>Tỉnh/Vùng chứa chi nhánh. Null với dữ liệu cũ trước khi có cấp tỉnh.</summary>
    public Guid? ProvinceId { get; private set; }
    public string? Address { get; private set; }
    public string? ManagerName { get; private set; }

    public void Update(string name, Guid? provinceId, string? address, string? managerName)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên chi nhánh không được để trống.");
        Name = name.Trim();
        ProvinceId = provinceId;
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        ManagerName = string.IsNullOrWhiteSpace(managerName) ? null : managerName.Trim();
    }
}
