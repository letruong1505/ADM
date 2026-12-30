using AssetManager.Client.Services;

namespace AssetManager.Client.Tests;

public class VietSearchTests
{
    [Theory]
    [InlineData("máy lạnh", "Điều hòa âm trần 36.000 BTU")]
    [InlineData("may lanh", "Máy lạnh Daikin 2 HP")]
    [InlineData("MÁY LẠNH", "Điều hoà tủ đứng")]
    [InlineData("dieu hoa", "Máy lạnh treo tường")]
    [InlineData("đầu ghi", "Đầu ghi camera 32 kênh")]
    [InlineData("tivi", "TV Samsung 65 inch")]
    [InlineData("loa  sub", "Loa sub 18 inch")]
    public void Matches_name_with_or_without_accents_and_other_names(string query, string name) =>
        Assert.True(VietSearch.Matches(query, "DL-25-00007", name));

    [Fact]
    public void Does_not_match_unrelated_or_empty()
    {
        Assert.False(VietSearch.Matches("máy lạnh", "AT-26-00001", "Loa sub 18 inch"));
        Assert.True(VietSearch.Matches("", "x"));
        Assert.True(VietSearch.Matches("dl-25", "DL-25-00007", "Điều hòa"));
    }
}
