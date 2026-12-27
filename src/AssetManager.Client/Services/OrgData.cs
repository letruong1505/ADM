namespace AssetManager.Client.Services;

public sealed record ProvinceInfo(Guid Id, string Code, string Name);

public sealed record BranchInfo(Guid Id, string Code, string Name, Guid? ProvinceId, string Address, string ManagerName);

public sealed record LocationInfo(Guid Id, Guid BranchId, string Name, string Kind, Guid? ParentId);

/// <summary>Cây đơn vị trong phạm vi người dùng, nạp từ /api/org.</summary>
public sealed class OrgData
{
    public static readonly OrgData Empty = new(new(), new(), new());

    public OrgData(List<ProvinceInfo> provinces, List<BranchInfo> branches, List<LocationInfo> locations)
    {
        Provinces = provinces;
        Branches = branches;
        Locations = locations;
    }

    public List<ProvinceInfo> Provinces { get; }
    public List<BranchInfo> Branches { get; }
    public List<LocationInfo> Locations { get; }

    public static OrgData Parse(JsonElement e) => new(
        e.GetProperty("provinces").EnumerateArray().Select(p => new ProvinceInfo(p.GetGuid("id"), p.Str("code"), p.Str("name"))).ToList(),
        e.GetProperty("branches").EnumerateArray().Select(b => new BranchInfo(b.GetGuid("id"), b.Str("code"), b.Str("name"),
            b.GuidOrNull("provinceId"), b.Str("address"), b.Str("managerName"))).ToList(),
        e.GetProperty("locations").EnumerateArray().Select(l => new LocationInfo(l.GetGuid("id"), l.GetGuid("branchId"), l.Str("name"),
            l.Str("kind"), l.GuidOrNull("parentId"))).ToList());

    public string LocationPath(Guid? id)
    {
        if (id is null) return string.Empty;
        var loc = Locations.FirstOrDefault(l => l.Id == id);
        if (loc is null) return string.Empty;
        var parent = loc.ParentId is { } p ? Locations.FirstOrDefault(l => l.Id == p) : null;
        return parent is null ? loc.Name : $"{parent.Name} / {loc.Name}";
    }

    public IEnumerable<LocationInfo> LocationsOf(Guid branchId) => Locations.Where(l => l.BranchId == branchId);

    /// <summary>Danh sách vị trí của chi nhánh, tầng trước rồi các phòng trong tầng, để đưa vào hộp chọn.</summary>
    public List<Item<Guid?>> LocationChoices(Guid branchId)
    {
        var list = new List<Item<Guid?>> { new(null, "(Chưa gán - để trong kho chung)") };
        var all = LocationsOf(branchId).ToList();
        foreach (var top in all.Where(l => l.ParentId is null).OrderBy(l => l.Name))
        {
            list.Add(new Item<Guid?>(top.Id, top.Name));
            foreach (var child in all.Where(l => l.ParentId == top.Id).OrderBy(l => l.Name))
                list.Add(new Item<Guid?>(child.Id, $"{top.Name} / {child.Name}"));
        }
        return list;
    }

    public string BranchLabel(BranchInfo b)
    {
        var province = b.ProvinceId is { } p ? Provinces.FirstOrDefault(x => x.Id == p)?.Name : null;
        return province is null ? $"{b.Code} - {b.Name}" : $"{b.Code} - {b.Name} ({province})";
    }
}
