using Xunit;

namespace GroupBy.Tests;

/// <summary>가로 한 줄: 항목을 한 줄에 모두 놓고, 창에 다 안 들어가면 좌우로 스크롤한다.</summary>
public class SingleRowTests
{
    [Theory]
    [InlineData(50, 20, 50)] // 창보다 많아도 다음 줄로 넘기지 않는다
    [InlineData(5, 20, 5)]
    [InlineData(1, 20, 2)] // 창 폭 최소 2칸은 그대로
    public void SingleRow_KeepsEveryItemOnOneLine(int count, int max, int expected) =>
        Assert.Equal(expected, GridSize.SingleRow.LayoutColumns(count, max));

    [Theory]
    [InlineData(50, 20)]
    [InlineData(3, 20)]
    public void Grid_WrapsAtItsOwnColumns(int count, int max) =>
        Assert.Equal(4, new GridSize(4, 3).LayoutColumns(count, max));

    [Fact]
    public void Grid_NarrowScreen_WrapsAtScreenWidth() =>
        Assert.Equal(2, new GridSize(4, 3).LayoutColumns(50, 2));

    [Fact]
    public void SingleRow_WindowStillFitsScreen() =>
        Assert.Equal(20, GridSize.SingleRow.ColumnsFor(50, 20));
}
