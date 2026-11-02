namespace GroupBy.Tests;

public class PanelLayoutTests
{
    [Fact]
    public void Default_IsUserChosenSize()
    {
        Assert.Equal(300, PanelLayout.Width);
        Assert.Equal(15, PanelLayout.Padding);
    }

    [Fact]
    public void BoxesFillInnerWidthWithEvenGaps()
    {
        var l = PanelLayout.Default;
        Assert.Equal(270, l.InnerWidth);
        Assert.Equal(12, l.Gap);
        Assert.Equal(82, l.BoxSize);
        Assert.Equal(l.InnerWidth, l.BoxSize * 3 + l.Gap * 2); // 양쪽 끝이 제목과 나란하다
        Assert.True(l.TileHeight > l.BoxSize);
        Assert.True(l.MiniIcon * 2 < l.BoxSize);
    }

    [Fact]
    public void FourItemsFit()
    {
        var l = PanelLayout.Default;
        Assert.Equal(l.InnerWidth + PanelLayout.ItemOverhang * 2, l.ItemWidth * 4);
        Assert.True(l.ItemIcon < l.ItemWidth);
        Assert.True(l.ItemHeight > l.ItemIcon);
    }
}
