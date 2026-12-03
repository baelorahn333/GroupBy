namespace GroupBy.Tests;

public class MoveGripTests
{
    const double M = PanelLayout.ScreenMargin;

    [Fact]
    public void InsideScreen_StaysWhereDragged() => Assert.Equal(500, PanelLayout.ClampLeft(500, 300, 0, 1536));

    [Fact]
    public void PastLeftEdge_StopsAtMargin() => Assert.Equal(M, PanelLayout.ClampLeft(-200, 300, 0, 1536));

    [Fact]
    public void PastRightEdge_StopsAtMargin() => Assert.Equal(1536 - 300 - M, PanelLayout.ClampLeft(1400, 300, 0, 1536));

    [Fact]
    public void WiderThanScreen_KeepsLeftMargin() => Assert.Equal(M, PanelLayout.ClampLeft(300, 2000, 0, 1536));

    [Fact]
    public void ScreenNotAtZero_UsesItsEdges() => Assert.Equal(-1920 + M, PanelLayout.ClampLeft(-5000, 300, -1920, 0));

    [Fact]
    public void Place_DefaultIsTaskbarIcon_AndIsRemembered()
    {
        using var t = new TempDir();
        var p = new Paths(t.Path); p.EnsureDirs();
        var c = Store.Load(p);
        Assert.Null(c.PanelCenterX); // 처음에는 작업표시줄 아이콘 위
        c.PanelCenterX = 812.5;
        Store.Save(c, p);
        Assert.Equal(812.5, Store.Load(p).PanelCenterX);
    }
}
