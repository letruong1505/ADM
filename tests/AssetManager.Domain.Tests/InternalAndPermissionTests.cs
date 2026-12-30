using AssetManager.Domain;
using Xunit;

namespace AssetManager.Domain.Tests;

public class InternalAndPermissionTests
{
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid Vip3 = Guid.NewGuid();
    private static readonly Guid Vip5 = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 30);

    [Fact]
    public void Internal_Announce_Moves_Rooms_Keeps_Status_And_Records_Origin()
    {
        var asset = new Asset("AT-26-00001", "Loa sub", Branch, 45_000_000, 60, new DateOnly(2026, 3, 1));
        asset.AssignTo(Vip3, null);
        var notice = new TransferOrder("NB-2026-0001", TransferKind.Internal, Branch, Branch, Vip5, "Đổi loa", Today, Guid.NewGuid());
        Assert.Throws<DomainRuleException>(() => notice.Announce(Today)); // chưa có tài sản

        notice.AddAsset(asset);
        notice.Announce(Today);

        Assert.Equal(TransferStatus.Completed, notice.Status);
        Assert.Equal(Vip3, notice.Lines[0].FromDepartmentId);
        Assert.Equal(Vip5, asset.DepartmentId);
        Assert.Equal(Branch, asset.CurrentBranchId);
        Assert.Null(asset.ActiveTransferId);
        Assert.Throws<DomainRuleException>(() => notice.Announce(Today));
    }

    [Fact]
    public void Announce_Rejects_Asset_Already_In_Target_And_Non_Internal()
    {
        var asset = new Asset("AT-26-00002", "Micro", Branch, 6_000_000, 24, new DateOnly(2026, 3, 1));
        asset.AssignTo(Vip5, null);
        var notice = new TransferOrder("NB-2026-0002", TransferKind.Internal, Branch, Branch, Vip5, "Thử", Today, Guid.NewGuid());
        notice.AddAsset(asset);
        Assert.Throws<DomainRuleException>(() => notice.Announce(Today));

        var cross = new TransferOrder("DC-1", TransferKind.CrossBranch, Branch, Guid.NewGuid(), null, "Thử", Today, Guid.NewGuid());
        Assert.Throws<DomainRuleException>(() => cross.Announce(Today));
    }

    [Fact]
    public void Permissions_Defaults_Choices_And_Chief_Override()
    {
        var legacy = new UserAccount("kt", "Kế toán", null, UserRole.Accountant, "h", "r");
        legacy.GrantAccess(UserRole.Accountant, false, new[] { Branch });
        Assert.Equal(Permissions.All.Count, legacy.Permissions.Count); // tài khoản cũ: kế toán đủ quyền như trước

        legacy.SetPermissions(new[] { Permissions.Internal, "  " });
        Assert.True(legacy.HasPermission(Permissions.Internal));
        Assert.False(legacy.HasPermission(Permissions.Assets));
        Assert.Throws<DomainRuleException>(() => legacy.SetPermissions(new[] { "xoa" }));

        legacy.SetPermissions(Array.Empty<string>());
        Assert.Empty(legacy.Permissions);

        var manager = new UserAccount("ql", "Quản lý", null, UserRole.BranchManager, "h", "r");
        manager.GrantAccess(UserRole.BranchManager, false, new[] { Branch });
        Assert.Empty(manager.Permissions);
        manager.SetPermissions(new[] { Permissions.Internal });
        Assert.True(manager.HasPermission(Permissions.Internal));

        var director = new UserAccount("gd", "Giám đốc", null, UserRole.Director, "h", "r");
        director.GrantAccess(UserRole.Director, true, Array.Empty<Guid>());
        Assert.Throws<DomainRuleException>(() => director.SetPermissions(new[] { Permissions.Assets }));

        var chief = new UserAccount("ktt", "Kế toán trưởng", null, UserRole.Accountant, "h", "r");
        chief.GrantAccess(UserRole.Accountant, true, Array.Empty<Guid>());
        chief.SetPermissions(Array.Empty<string>());
        Assert.Equal(Permissions.All.Count, chief.Permissions.Count);
    }
}
