namespace AssetManager.Domain;

/// <summary>Phòng ban thuộc một chi nhánh.</summary>
public sealed class Department
{
    private Department()
    {
        Name = string.Empty;
    }

    public Department(Guid branchId, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên phòng ban không được để trống.");

        Id = Guid.NewGuid();
        BranchId = branchId;
        Name = name.Trim();
    }

    public Guid Id { get; }
    public Guid BranchId { get; }
    public string Name { get; }
}
