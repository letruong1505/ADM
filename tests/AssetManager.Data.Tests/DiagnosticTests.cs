using AssetManager.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Data.Tests;

public sealed class DiagnosticTests
{
    [Fact]
    public async Task Dump_Raw_Rows_And_Reloaded_Values()
    {
        var db = new TestDb { CurrentUser = new FixedUser(Guid.Parse("11111111-1111-1111-1111-111111111111")) };
        try
        {
            var branch = new Branch("HN", "Hà Nội");
            using (var ctx = db.Create())
            {
                ctx.Branches.Add(branch);
                ctx.Assets.Add(new Asset("TB-9", "Máy", branch.Id, 5_000_000, 36, new DateOnly(2026, 1, 1)));
                await ctx.SaveChangesAsync();
            }

            var modelProps = string.Join(",", db.Create().Model.FindEntityType(typeof(Asset))!.GetProperties().Select(p => p.Name + "->" + p.GetColumnName()));
            var cols = db.RawRows("SELECT name AS Name FROM pragma_table_info('Assets')");
            var raw = modelProps + " || COLS: " + cols;
            var audit = db.RawRows("SELECT * FROM AuditLog");

            using var check = db.Create();
            var asset = await check.Assets.SingleAsync();
            Assert.Fail(
                $"RAW ASSETS: {raw}\nRAW AUDIT: {audit}\nLOADED: Life={asset.UsefulLifeMonths} Cur={asset.CurrentBranchId} Owner={asset.OwnerBranchId} Branch={branch.Id}");
        }
        finally
        {
            db.Dispose();
        }
    }

    private sealed record FixedUser(Guid Id) : AssetManager.Data.Auditing.ICurrentUser
    {
        Guid? AssetManager.Data.Auditing.ICurrentUser.UserId => Id;
    }
}
