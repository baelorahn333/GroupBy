using Xunit;

namespace GroupBy.Tests;

/// <summary>크게 보기: 그룹의 아이콘이 한눈에 다 보이는 배열을 고른다.</summary>
public class ExpandedViewTests
{
    const double ScreenW = 1536, AvailH = 700;

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(10)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(150)]
    public void AllItems_FitOnScreen_WithoutScrolling(int count)
    {
        var (cols, rows) = PanelLayout.ExpandedGrid(count, ScreenW, AvailH);
        Assert.True(cols * rows >= count);
        Assert.True(PanelLayout.ItemsWidth(cols) + PanelLayout.ScreenMargin * 2 <= ScreenW);
        Assert.True(rows * PanelLayout.Default.ItemHeight <= AvailH);
    }

    [Fact]
    public void Window_IsWiderThanTall_LikeTheScreen()
    {
        var (cols, rows) = PanelLayout.ExpandedGrid(50, ScreenW, AvailH);
        Assert.True(PanelLayout.ItemsWidth(cols) > rows * PanelLayout.Default.ItemHeight);
    }

    [Fact]
    public void FewItems_NoEmptyColumns() =>
        Assert.Equal((3, 1), PanelLayout.ExpandedGrid(3, ScreenW, AvailH));

    [Fact]
    public void NoItems_StillValid() =>
        Assert.Equal((1, 1), PanelLayout.ExpandedGrid(0, ScreenW, AvailH));

    [Fact]
    public void TooManyForScreen_UsesWidestWindow_RowsOverflowToScroll()
    {
        var (cols, rows) = PanelLayout.ExpandedGrid(1000, ScreenW, AvailH);
        Assert.Equal(PanelLayout.MaxItemColumns(ScreenW), cols);
        Assert.True(cols * rows >= 1000);
    }

    [Fact]
    public void SmallScreen_StillFitsWidth()
    {
        var (cols, _) = PanelLayout.ExpandedGrid(50, 400, 300);
        Assert.True(PanelLayout.ItemsWidth(cols) + PanelLayout.ScreenMargin * 2 <= 400);
    }
}
