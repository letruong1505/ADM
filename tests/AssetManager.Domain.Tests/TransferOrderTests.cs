using AssetManager.Domain;
using Xunit;

namespace AssetManager.Domain.Tests;

public class TransferOrderTests
{
    private static readonly Guid HanoiId = Guid.NewGuid();
    private static readonly Guid DanangId = Guid.NewGuid();
    private static readonly Guid DeptId = Guid.NewGuid();
    private static readonly Guid AccountantId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 11, 28);

    private static Asset NewAsset(string code, Guid branchId) =>
        new(code, "Máy chiếu Epson EB-X51", branchId, 18_500_000, 36, new DateOnly(2026, 1, 1));

    private static TransferOrder NewCrossBranch() =>
        new("DC-2611-001", TransferKind.CrossBranch, HanoiId, DanangId, null, "Bổ sung cho chi nhánh Đà Nẵng", Today, AccountantId);

    [Fact]
    public void CrossBranch_HappyPath_MovesAssetAndKeepsOwner()
    {
        var asset = NewAsset("HN-TSCD-000123", HanoiId);
        var order = NewCrossBranch();

        order.AddAsset(asset);
        order.Submit();
        order.Dispatch(Today);
        Assert.Equal(AssetStatus.InTransit, asset.Status);

        order.MarkArrived();
        order.ConfirmReceived(asset);
        order.Complete(Today);

        Assert.Equal(TransferStatus.Completed, order.Status);
        Assert.Equal(DanangId, asset.CurrentBranchId);
        Assert.Equal(HanoiId, asset.OwnerBranchId);
        Assert.Null(asset.ActiveTransferId);
        Assert.Equal(AssetStatus.InStock, asset.Status);
    }

    [Fact]
    public void Asset_CannotBeInTwoOpenTransfers()
    {
        var asset = NewAsset("HN-TSCD-000200", HanoiId);
        var first = NewCrossBranch();
        var second = new TransferOrder("DC-2611-002", TransferKind.CrossBranch, HanoiId, DanangId, null, "Phiếu khác", Today, AccountantId);

        first.AddAsset(asset);

        Assert.Throws<DomainRuleException>(() => second.AddAsset(asset));
    }

    [Fact]
    public void AddAsset_NotInSourceBranch_Throws()
    {
        var asset = NewAsset("DN-TSCD-000001", DanangId);
        var order = NewCrossBranch();

        Assert.Throws<DomainRuleException>(() => order.AddAsset(asset));
    }

    [Fact]
    public void CrossBranch_SameBranch_Throws()
    {
        Assert.Throws<DomainRuleException>(() =>
            new TransferOrder("DC-X", TransferKind.CrossBranch, HanoiId, HanoiId, null, "Lý do", Today, AccountantId));
    }

    [Fact]
    public void Internal_RequiresSameBranchAndDepartment()
    {
        Assert.Throws<DomainRuleException>(() =>
            new TransferOrder("DC-X", TransferKind.Internal, HanoiId, DanangId, DeptId, "Lý do", Today, AccountantId));
        Assert.Throws<DomainRuleException>(() =>
            new TransferOrder("DC-X", TransferKind.Internal, HanoiId, HanoiId, null, "Lý do", Today, AccountantId));
    }

    [Fact]
    public void Submit_WithoutAssets_Throws()
    {
        var order = NewCrossBranch();

        Assert.Throws<DomainRuleException>(() => order.Submit());
    }

    [Fact]
    public void Cancel_BeforeDispatch_ReleasesAssets()
    {
        var asset = NewAsset("HN-TSCD-000300", HanoiId);
        var order = NewCrossBranch();
        order.AddAsset(asset);
        order.Submit();

        order.Cancel();

        Assert.Equal(TransferStatus.Cancelled, order.Status);
        Assert.Null(asset.ActiveTransferId);
        Assert.Equal(HanoiId, asset.CurrentBranchId);
    }

    [Fact]
    public void Cancel_AfterDispatch_Throws()
    {
        var asset = NewAsset("HN-TSCD-000301", HanoiId);
        var order = NewCrossBranch();
        order.AddAsset(asset);
        order.Submit();
        order.Dispatch(Today);

        Assert.Throws<DomainRuleException>(() => order.Cancel());
    }

    [Fact]
    public void Complete_WithUnscannedAsset_Throws()
    {
        var asset = NewAsset("HN-TSCD-000302", HanoiId);
        var order = NewCrossBranch();
        order.AddAsset(asset);
        order.Submit();
        order.Dispatch(Today);
        order.MarkArrived();

        Assert.Throws<DomainRuleException>(() => order.Complete(Today));
    }

    [Fact]
    public void Discrepancy_AssetStaysAtOriginAndIsReleased()
    {
        var received = NewAsset("HN-TSCD-000400", HanoiId);
        var missing = NewAsset("HN-TSCD-000401", HanoiId);
        var order = NewCrossBranch();
        order.AddAsset(received);
        order.AddAsset(missing);
        order.Submit();
        order.Dispatch(Today);
        order.MarkArrived();

        order.ConfirmReceived(received);
        order.ReportDiscrepancy(missing, "Không tìm thấy khi nhận, nghi thất lạc trên đường");
        order.Complete(Today);

        Assert.Equal(DanangId, received.CurrentBranchId);
        Assert.Equal(HanoiId, missing.CurrentBranchId);
        Assert.Null(missing.ActiveTransferId);
        Assert.Equal(AssetStatus.InStock, missing.Status);
    }

    [Fact]
    public void Discrepancy_RequiresNote()
    {
        var asset = NewAsset("HN-TSCD-000402", HanoiId);
        var order = NewCrossBranch();
        order.AddAsset(asset);
        order.Submit();
        order.Dispatch(Today);
        order.MarkArrived();

        Assert.Throws<DomainRuleException>(() => order.ReportDiscrepancy(asset, "   "));
    }

    [Fact]
    public void AssetInRepair_CannotBeTransferred()
    {
        var asset = NewAsset("HN-TSCD-000500", HanoiId);
        asset.MarkStatus(AssetStatus.Repair);
        var order = NewCrossBranch();

        Assert.Throws<DomainRuleException>(() => order.AddAsset(asset));
    }

    [Fact]
    public void StatusCannotChange_WhileAssetIsInDraftTransfer()
    {
        var asset = NewAsset("HN-TSCD-000501", HanoiId);
        var order = NewCrossBranch();
        order.AddAsset(asset);

        Assert.Throws<DomainRuleException>(() => asset.MarkStatus(AssetStatus.Repair));
    }

    [Fact]
    public void RemoveAsset_InDraft_UnlocksAsset()
    {
        var asset = NewAsset("HN-TSCD-000502", HanoiId);
        var order = NewCrossBranch();
        order.AddAsset(asset);

        order.RemoveAsset(asset);

        Assert.Null(asset.ActiveTransferId);
        Assert.Empty(order.Lines);
    }

    [Fact]
    public void CustodianChange_KeepsDepartment()
    {
        var asset = NewAsset("HN-TSCD-000600", HanoiId);
        asset.AssignTo(DeptId, null);
        var order = new TransferOrder("DC-NG-001", TransferKind.CustodianChange, HanoiId, HanoiId, null, "Đổi người dùng", Today, AccountantId);
        order.AddAsset(asset);
        order.Submit();
        order.Dispatch(Today);
        order.MarkArrived();
        order.ConfirmReceived(asset);

        order.Complete(Today);

        Assert.Equal(DeptId, asset.DepartmentId);
        Assert.Equal(HanoiId, asset.CurrentBranchId);
    }
}
