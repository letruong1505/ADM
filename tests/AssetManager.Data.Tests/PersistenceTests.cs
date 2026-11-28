using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;
using AssetManager.Domain;
using AssetManager.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Data.Tests;

public sealed class PersistenceTests : IDisposable
{
    private readonly TestDb _db = new();
    private static readonly DateOnly Today = new(2026, 11, 28);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Asset_RoundTrips_Through_Database()
    {
        var branchA = new Branch("HN", "Hà Nội");
        var branchB = new Branch("DN", "Đà Nẵng");
        using (var ctx = _db.Create())
        {
            ctx.Branches.AddRange(branchA, branchB);
            ctx.Assets.Add(new Asset("máy-01", "Máy lạnh", branchA.Id, 12_000_000, 60, new DateOnly(2026, 1, 1)));
            await ctx.SaveChangesAsync();
        }

        using var reload = _db.Create();
        var asset = await new AssetRepository(reload).GetByCodeAsync("MÁY-01");

        Assert.NotNull(asset);
        Assert.Equal("MÁY-01", asset!.Code);
        Assert.Equal(12_000_000m, asset.Cost);
        Assert.Equal(60, asset.UsefulLifeMonths);
        Assert.Equal(new DateOnly(2026, 1, 1), asset.DepreciationStart);
        Assert.Equal(branchA.Id, asset.OwnerBranchId);
        Assert.Equal(branchA.Id, asset.CurrentBranchId);
        Assert.Equal(AssetStatus.InStock, asset.Status);
    }

    [Fact]
    public async Task Transfer_Lock_Persists_And_Blocks_A_Second_Transfer()
    {
        var (branchA, branchB, assetId) = await SeedAssetInBranchA();

        Guid firstTransferId;
        using (var ctx = _db.Create())
        {
            var asset = await ctx.Assets.FindAsync(assetId);
            var first = new TransferOrder("DC-001", TransferKind.CrossBranch, branchA, branchB, null, "Chuyển kho", Today, Guid.NewGuid());
            first.AddAsset(asset!);
            first.Submit();
            ctx.Transfers.Add(first);
            await ctx.SaveChangesAsync();
            firstTransferId = first.Id;
        }

        using var reload = _db.Create();
        var locked = await reload.Assets.FindAsync(assetId);
        var second = new TransferOrder("DC-002", TransferKind.CrossBranch, branchA, branchB, null, "Chuyển khác", Today, Guid.NewGuid());

        Assert.Equal(firstTransferId, locked!.ActiveTransferId);
        Assert.Throws<DomainRuleException>(() => second.AddAsset(locked));
    }

    [Fact]
    public async Task Completed_Transfer_Moves_Asset_And_Clears_Lock()
    {
        var (branchA, branchB, assetId) = await SeedAssetInBranchA();

        Guid transferId;
        using (var ctx = _db.Create())
        {
            var asset = await ctx.Assets.FindAsync(assetId);
            var transfer = new TransferOrder("DC-010", TransferKind.CrossBranch, branchA, branchB, null, "Chuyển kho", Today, Guid.NewGuid());
            transfer.AddAsset(asset!);
            transfer.Submit();
            ctx.Transfers.Add(transfer);
            await ctx.SaveChangesAsync();
            transferId = transfer.Id;
        }

        using (var ctx = _db.Create())
        {
            var transfer = await new TransferRepository(ctx).GetWithLinesAsync(transferId);
            var asset = transfer!.Lines.Single().Asset;

            transfer.Dispatch(Today);
            transfer.MarkArrived();
            transfer.ConfirmReceived(asset);
            transfer.Complete(Today);
            await ctx.SaveChangesAsync();
        }

        using var check = _db.Create();
        var moved = await check.Assets.FindAsync(assetId);
        Assert.Equal(branchB, moved!.CurrentBranchId);
        Assert.Equal(branchA, moved.OwnerBranchId);
        Assert.Null(moved.ActiveTransferId);
        Assert.Equal(AssetStatus.InStock, moved.Status);
    }

    [Fact]
    public async Task Audit_Log_Records_Changes_Without_Sensitive_Values()
    {
        var userId = Guid.NewGuid();
        var db = new TestDb { CurrentUser = new FixedUser(userId) };
        try
        {
            using (var ctx = db.Create())
            {
                ctx.Users.Add(new UserAccount("admin", "Quản trị", null, UserRole.Accountant, "secret-hash-value", "recovery-hash-value"));
                await ctx.SaveChangesAsync();
            }

            using var check = db.Create();
            var entry = await check.AuditLog.SingleAsync(a => a.EntityType == "UserAccount");

            Assert.Equal("Create", entry.Action);
            Assert.Equal(userId, entry.UserId);
            Assert.Contains("Username", entry.Changes);
            Assert.DoesNotContain("PasswordHash", entry.Changes);
            Assert.DoesNotContain("secret-hash-value", entry.Changes);
        }
        finally
        {
            db.Dispose();
        }
    }

    [Fact]
    public async Task Audit_Log_Rejects_Update_And_Delete()
    {
        using (var ctx = _db.Create())
        {
            ctx.Branches.Add(new Branch("HN", "Hà Nội"));
            await ctx.SaveChangesAsync();
        }

        using var ctx2 = _db.Create();
        var entry = await ctx2.AuditLog.FirstAsync();
        ctx2.Entry(entry).State = EntityState.Modified;

        await Assert.ThrowsAsync<InvalidOperationException>(() => ctx2.SaveChangesAsync());

        ctx2.ChangeTracker.Clear();
        var again = await ctx2.AuditLog.FirstAsync();
        ctx2.Entry(again).State = EntityState.Deleted;

        await Assert.ThrowsAsync<InvalidOperationException>(() => ctx2.SaveChangesAsync());
    }

    [Fact]
    public async Task Failed_Logins_Lock_The_Account_And_Persist()
    {
        var now = DateTimeOffset.UtcNow;
        using (var ctx = _db.Create())
        {
            var user = new UserAccount("ketoan", "Kế toán", null, UserRole.Accountant, "hash", "recovery");
            ctx.Users.Add(user);
            await ctx.SaveChangesAsync();
        }

        using (var ctx = _db.Create())
        {
            var user = await new UserRepository(ctx).GetByUsernameAsync("KETOAN");
            for (var i = 0; i < LockoutPolicy.Threshold; i++)
                user!.RecordFailedLogin(now);
            await ctx.SaveChangesAsync();
        }

        using var check = _db.Create();
        var reloaded = await check.Users.SingleAsync();
        Assert.True(reloaded.IsLockedAt(now));
        Assert.False(reloaded.IsLockedAt(now.AddMinutes(16)));
    }

    private async Task<(Guid BranchA, Guid BranchB, Guid AssetId)> SeedAssetInBranchA()
    {
        var branchA = new Branch("HN", "Hà Nội");
        var branchB = new Branch("DN", "Đà Nẵng");
        var asset = new Asset("TB-001", "Máy in", branchA.Id, 5_000_000, 36, new DateOnly(2026, 1, 1));
        using (var ctx = _db.Create())
        {
            ctx.Branches.AddRange(branchA, branchB);
            ctx.Assets.Add(asset);
            await ctx.SaveChangesAsync();
        }
        return (branchA.Id, branchB.Id, asset.Id);
    }

    private sealed record FixedUser(Guid Id) : ICurrentUser
    {
        Guid? ICurrentUser.UserId => Id;
    }
}
