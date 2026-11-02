namespace GroupBy.Tests;

public class PanelLayoutTests : IDisposable
{
    readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public void Defaults_AreUserChosenSize()
    {
        var c = new Config();
        Assert.Equal(300, c.PanelWidth);
        Assert.Equal(15, c.PanelPadding);
    }

    [Fact]
    public void For_DefaultSize_BoxesFillInnerWidthWithEvenGaps()
    {
        var l = PanelLayout.For(300, 15);
        Assert.Equal(270, l.InnerWidth);
        Assert.Equal(12, l.Gap);
        Assert.Equal(82, l.BoxSize);
        Assert.Equal(l.InnerWidth, l.BoxSize * 3 + l.Gap * 2); // 양쪽 끝이 제목과 나란하다
        Assert.True(l.TileHeight > l.BoxSize);
        Assert.True(l.MiniIcon * 2 < l.BoxSize);
    }

    [Fact]
    public void For_DefaultSize_FourItemsFit()
    {
        var l = PanelLayout.For(300, 15);
        Assert.Equal(l.InnerWidth + PanelLayout.ItemOverhang * 2, l.ItemWidth * 4);
        Assert.True(l.ItemIcon < l.ItemWidth);
        Assert.True(l.ItemHeight > l.ItemIcon);
    }

    [Fact]
    public void For_WiderWindow_MakesTilesBigger()
    {
        Assert.True(PanelLayout.For(560, 16).BoxSize > PanelLayout.For(280, 16).BoxSize);
    }

    [Fact]
    public void For_BiggerPadding_MakesTilesSmaller()
    {
        Assert.True(PanelLayout.For(340, 32).BoxSize < PanelLayout.For(340, 6).BoxSize);
    }

    [Fact]
    public void For_Smallest_StillUsable()
    {
        var l = PanelLayout.For(PanelLayout.MinWidth, PanelLayout.MaxPadding);
        Assert.True(l.BoxSize >= 48);
        Assert.True(l.ItemIcon >= 28);
    }

    [Theory]
    [InlineData(100, 0, PanelLayout.MinWidth, PanelLayout.MinPadding)]
    [InlineData(9999, 500, PanelLayout.MaxWidth, PanelLayout.MaxPadding)]
    public void Load_OutOfRange_Clamped(double w, double pad, double expectW, double expectPad)
    {
        var p = new Paths(_t.Path); p.EnsureDirs();
        File.WriteAllText(p.ConfigFile, $$"""{"PanelWidth":{{w}},"PanelPadding":{{pad}}}""");
        var c = Store.Load(p);
        Assert.Equal(expectW, c.PanelWidth);
        Assert.Equal(expectPad, c.PanelPadding);
    }

    [Fact]
    public void Save_RoundTrips()
    {
        var p = new Paths(_t.Path); p.EnsureDirs();
        Store.Save(new Config { PanelWidth = 400, PanelPadding = 10 }, p);
        var r = Store.Load(p);
        Assert.Equal(400, r.PanelWidth);
        Assert.Equal(10, r.PanelPadding);
    }
}
