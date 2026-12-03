using Xunit;

namespace GroupBy.Tests;

/// <summary>크게 보기: 아이콘 수와 상관없이 화면의 3/4 크기로 열고, 이름이 세 줄까지 보이는 큰 칸을 쓴다.</summary>
public class ExpandedViewTests
{
    const double ScreenW = 1536, ScreenH = 816, Chrome = 90;

    [Fact]
    public void Window_IsAboutThreeQuartersOfTheScreen()
    {
        var (cols, rows) = PanelLayout.ExpandedGrid(ScreenW, ScreenH, Chrome);
        double width = PanelLayout.ExpandedWidth(cols);
        double height = rows * PanelLayout.ExpandedItemHeight + Chrome;

        Assert.InRange(width, ScreenW * 0.75 - PanelLayout.ExpandedItemWidth, ScreenW * 0.75 + PanelLayout.ItemOverhang * 2);
        Assert.InRange(height, ScreenH * 0.75 - PanelLayout.ExpandedItemHeight, ScreenH * 0.75);
    }

    [Fact]
    public void WideScreen_ShowsMoreColumnsThanTheNormalView() =>
        Assert.True(PanelLayout.ExpandedGrid(ScreenW, ScreenH, Chrome).Columns > 4);

    [Fact]
    public void Cells_AreBiggerThanNormal_SoNamesFit()
    {
        Assert.True(PanelLayout.ExpandedItemWidth > PanelLayout.Default.ItemWidth);
        Assert.True(PanelLayout.ExpandedItemHeight > PanelLayout.Default.ItemHeight);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(30, true)]
    [InlineData(50, true)]
    [InlineData(70, false)]
    public void DropOnFolder_CenterPutsInside_EdgesReorder(double x, bool inside) =>
        Assert.Equal(inside, PanelLayout.IsDropCenter(x, 80));

    [Fact]
    public void TinyScreen_StillAtLeastOneCell()
    {
        Assert.Equal((1, 1), PanelLayout.ExpandedGrid(100, 100, Chrome));
    }

    [Fact]
    public void FitsInsideTheScreen()
    {
        var (cols, rows) = PanelLayout.ExpandedGrid(400, 300, Chrome);
        Assert.True(PanelLayout.ExpandedWidth(cols) <= 400);
        Assert.True(rows * PanelLayout.ExpandedItemHeight + Chrome <= 300 || rows == 1);
    }
}
