namespace AssetManager.Domain;

/// <summary>Loại vị trí trong chi nhánh.</summary>
public enum LocationKind
{
    Floor,
    Room,
    Storage,
    Bar,
    Office,
    Other
}

/// <summary>
/// Vị trí thuộc một chi nhánh: tầng/khu (cấp trên) hoặc phòng, quầy, kho (cấp dưới, có ParentId là tầng).
/// Giữ tên lớp Department để tương thích dữ liệu cũ (phòng ban).
/// </summary>
public sealed class Department
{
    private Department()
    {
        Name = string.Empty;
    }

    public Department(Guid branchId, string name, LocationKind kind = LocationKind.Room, Guid? parentId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên phòng ban không được để trống.");

        Id = Guid.NewGuid();
        BranchId = branchId;
        Name = name.Trim();
        Kind = kind;
        ParentId = parentId;
    }

    public Guid Id { get; }
    public Guid BranchId { get; }
    public string Name { get; private set; }
    public LocationKind Kind { get; private set; } = LocationKind.Room;

    /// <summary>Tầng/khu chứa vị trí này; null nếu là tầng hoặc vị trí cấp đầu.</summary>
    public Guid? ParentId { get; private set; }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Tên vị trí không được để trống.");
        Name = name.Trim();
    }
}
