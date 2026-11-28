using Xunit;
using AssetManager.Domain;

namespace AssetManager.Domain.Tests;

public sealed class CustodyTests
{
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid Accountant = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);

    private static Asset NewAsset() =>
        new("HN-TSCD-000001", "Máy lạnh", BranchId, 10_000_000, 36, new DateOnly(2026, 1, 1));

    [Fact]
    public void ChangeCustodian_RecordsHistory_AndUpdatesAsset()
    {
        var asset = NewAsset();
        var manager = Guid.NewGuid();
        var dept = Guid.NewGuid();

        var change = asset.ChangeCustodian(dept, manager, new DateOnly(2026, 11, 1), "Điều phối nhân sự", "QD-12", Accountant, Now);

        Assert.Equal((Guid?)manager, asset.ManagerId);
        Assert.Equal((Guid?)dept, asset.DepartmentId);
        Assert.Equal(asset.Id, change.AssetId);
        Assert.Null(change.FromManagerId);
        Assert.Equal(manager, change.ToManagerId);
        Assert.Equal("QD-12", change.DocumentRef);
        Assert.Equal(Accountant, change.RecordedByUserId);
    }

    [Fact]
    public void ChangeCustodian_KeepsLocation_AndBranches()
    {
        var asset = NewAsset();
        asset.ChangeCustodian(null, Guid.NewGuid(), DateOnly.FromDateTime(Now.DateTime), "Bàn giao", null, Accountant, Now);

        Assert.Equal(BranchId, asset.CurrentBranchId);
        Assert.Equal(BranchId, asset.OwnerBranchId);
        Assert.Null(asset.ActiveTransferId);
    }

    [Fact]
    public void ChangeCustodian_RequiresSuccessor()
    {
        var asset = NewAsset();
        var ex = Assert.Throws<DomainRuleException>(() =>
            asset.ChangeCustodian(null, Guid.Empty, DateOnly.FromDateTime(Now.DateTime), "Nghỉ việc", null, Accountant, Now));
        Assert.Contains("người quản lý", ex.Message);
    }

    [Fact]
    public void ChangeCustodian_RequiresReason()
    {
        var asset = NewAsset();
        Assert.Throws<DomainRuleException>(() =>
            asset.ChangeCustodian(null, Guid.NewGuid(), DateOnly.FromDateTime(Now.DateTime), "  ", null, Accountant, Now));
    }

    [Fact]
    public void ChangeCustodian_RejectsNoOpChange()
    {
        var asset = NewAsset();
        var manager = Guid.NewGuid();
        asset.ChangeCustodian(null, manager, DateOnly.FromDateTime(Now.DateTime), "Lần 1", null, Accountant, Now);

        Assert.Throws<DomainRuleException>(() =>
            asset.ChangeCustodian(null, manager, DateOnly.FromDateTime(Now.DateTime), "Lần 2", null, Accountant, Now));
    }

    [Fact]
    public void ChangeCustodian_RejectsDisposedAsset()
    {
        var asset = NewAsset();
        asset.MarkStatus(AssetStatus.Disposed);

        Assert.Throws<DomainRuleException>(() =>
            asset.ChangeCustodian(null, Guid.NewGuid(), DateOnly.FromDateTime(Now.DateTime), "Sai", null, Accountant, Now));
    }

    [Fact]
    public void Notification_MarkRead_KeepsFirstReadTime()
    {
        var n = new Notification(Accountant, "Tài khoản được khôi phục", Now);
        Assert.Null(n.ReadAtUtc);

        n.MarkRead(Now);
        n.MarkRead(Now.AddHours(1));

        Assert.Equal((DateTimeOffset?)Now, n.ReadAtUtc);
    }

    [Fact]
    public void Notification_RejectsEmptyMessage()
    {
        Assert.Throws<DomainRuleException>(() => new Notification(Accountant, " ", Now));
    }
}
