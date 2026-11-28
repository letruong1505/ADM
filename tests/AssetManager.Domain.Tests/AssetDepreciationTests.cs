using AssetManager.Domain;
using Xunit;

namespace AssetManager.Domain.Tests;

public class AssetDepreciationTests
{
    private static Asset Make(decimal cost, int months, DateOnly start) =>
        new("HN-TSCD-000001", "Tài sản thử", Guid.NewGuid(), cost, months, start);

    [Fact]
    public void MonthlyDepreciation_RoundsDownToWholeDong()
    {
        var asset = Make(1_000_000, 3, new DateOnly(2026, 1, 1));

        Assert.Equal(333_333m, asset.MonthlyDepreciation);
        Assert.Equal(333_333m, asset.AccumulatedDepreciation(1));
        Assert.Equal(666_666m, asset.AccumulatedDepreciation(2));
    }

    [Fact]
    public void FinalMonth_CatchesUpRemainder_SoTotalEqualsCost()
    {
        var asset = Make(1_000_000, 3, new DateOnly(2026, 1, 1));

        Assert.Equal(1_000_000m, asset.AccumulatedDepreciation(3));
        Assert.Equal(0m, asset.NetBookValue(3));
    }

    [Fact]
    public void MonthsElapsed_CountsFromStartMonthInclusive()
    {
        var asset = Make(1_000_000, 12, new DateOnly(2026, 3, 15));

        Assert.Equal(0, asset.MonthsElapsed(new DateOnly(2026, 2, 28)));
        Assert.Equal(1, asset.MonthsElapsed(new DateOnly(2026, 3, 1)));
        Assert.Equal(3, asset.MonthsElapsed(new DateOnly(2026, 5, 31)));
    }

    [Fact]
    public void MonthsElapsed_CapsAtUsefulLife()
    {
        var asset = Make(1_000_000, 12, new DateOnly(2026, 1, 1));

        Assert.Equal(12, asset.MonthsElapsed(new DateOnly(2030, 1, 1)));
    }

    [Fact]
    public void InvalidCostOrLifeOrCode_Throws()
    {
        Assert.Throws<DomainRuleException>(() => Make(0, 12, new DateOnly(2026, 1, 1)));
        Assert.Throws<DomainRuleException>(() => Make(1000, 0, new DateOnly(2026, 1, 1)));
        Assert.Throws<DomainRuleException>(() =>
            new Asset("  ", "Tên", Guid.NewGuid(), 1000, 12, new DateOnly(2026, 1, 1)));
    }
}
