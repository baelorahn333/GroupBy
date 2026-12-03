namespace GroupBy.Tests;

public class LayoutChoiceTests
{
    [Theory]
    [InlineData("3,3", 3, 3)]
    [InlineData("4,4", 4, 4)]
    [InlineData("2,6", 6, 2)]
    [InlineData(" 1 , 5 ", 5, 1)]
    public void Parse_Valid(string text, int cols, int rows)
    {
        Assert.True(GridSize.TryParse(text, out var g));
        Assert.Equal(new GridSize(cols, rows), g);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("3x3")]   // 열x행 형식은 받지 않는다
    [InlineData("0,3")]
    [InlineData("3,0")]
    [InlineData("2,13")]
    [InlineData("31,2")]
    public void Parse_Invalid(string text) => Assert.False(GridSize.TryParse(text, out _));

    [Fact]
    public void ToString_AndSingleRow()
    {
        Assert.Equal("3×3", new GridSize(3, 3).ToString());
        Assert.Equal("6×2", new GridSize(6, 2).ToString()); // 표시는 예전처럼 열×행
        Assert.Equal("가로 한 줄", GridSize.SingleRow.ToString());
    }

    [Fact]
    public void SingleRow_UsesAllItems_UpToMax()
    {
        Assert.Equal(7, GridSize.SingleRow.ColumnsFor(7, 12));
        Assert.Equal(12, GridSize.SingleRow.ColumnsFor(40, 12));
        Assert.Equal(4, new GridSize(4, 4).ColumnsFor(99, 12));
        Assert.Equal(5, new GridSize(9, 2).ColumnsFor(3, 5));  // 화면에 들어가는 만큼만
        Assert.Equal(2, GridSize.SingleRow.ColumnsFor(1, 12)); // 너무 좁아지지 않게
    }

    [Theory]
    [InlineData(3, 300)]
    [InlineData(4, 394)]
    public void GroupWidth_KeepsTileSize(int cols, double width) =>
        Assert.Equal(width, PanelLayout.GroupWidth(cols));

    [Fact]
    public void ItemWidth_FourColumnsIsDefaultPanel() => Assert.Equal(300, PanelLayout.ItemsWidth(4));

    [Fact]
    public void MaxColumns_FitsScreen()
    {
        Assert.Equal(15, PanelLayout.MaxGroupColumns(1536));
        Assert.True(PanelLayout.GroupWidth(PanelLayout.MaxGroupColumns(1536)) <= 1536);
    }

    [Fact]
    public void Config_DefaultsAndRoundTrip()
    {
        using var t = new TempDir();
        var p = new Paths(t.Path); p.EnsureDirs();
        var c = Store.Load(p);
        Assert.Equal(new GridSize(3, 3), c.GroupGrid);
        Assert.Equal(new GridSize(4, 4), c.ItemGrid);
        c.GroupGrid = new GridSize(5, 2);
        c.ItemGrid = GridSize.SingleRow;
        Store.Save(c, p);
        var r = Store.Load(p);
        Assert.Equal(new GridSize(5, 2), r.GroupGrid);
        Assert.True(r.ItemGrid.IsSingleRow);
    }

    [Fact]
    public void Load_BadGrid_FallsBack()
    {
        using var t = new TempDir();
        var p = new Paths(t.Path); p.EnsureDirs();
        File.WriteAllText(p.ConfigFile, """{"GroupGrid":{"Columns":99,"Rows":-1},"ItemGrid":null}""");
        var c = Store.Load(p);
        Assert.Equal(new GridSize(3, 3), c.GroupGrid);
        Assert.Equal(new GridSize(4, 4), c.ItemGrid);
    }

    [Theory]
    [InlineData(@"C:\a", "폴더", true)]
    [InlineData(@"C:\a", "없는이름", false)]
    [InlineData(@"C:\a", "", false)]
    [InlineData(@"C:\a", null, false)]
    public void DropTarget(string _, string? name, bool sub)
    {
        using var t = new TempDir();
        t.Sub("폴더");
        var r = FolderOps.DropTarget(t.Path, name);
        Assert.Equal(sub ? Path.Combine(t.Path, "폴더") : t.Path, r);
    }
}

public class PreviewGridTests
{
    [Fact]
    public void Default_IsTwoByTwo_SameIconSizeAsBefore()
    {
        Assert.Equal(new GridSize(2, 2), new Config().PreviewGrid);
        Assert.Equal(PanelLayout.Default.MiniIcon, PanelLayout.PreviewIcon(new GridSize(2, 2)));
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(6, 6)]
    [InlineData(4, 1)]
    public void PreviewIcon_FitsInsideBox(int c, int r)
    {
        var icon = PanelLayout.PreviewIcon(new GridSize(c, r));
        Assert.True(icon >= 8);
        Assert.True(icon * Math.Max(c, r) < PanelLayout.Default.BoxSize);
    }

    [Fact]
    public void BiggerGrid_SmallerIcons() =>
        Assert.True(PanelLayout.PreviewIcon(new GridSize(4, 4)) < PanelLayout.PreviewIcon(new GridSize(3, 3)));

    [Theory]
    [InlineData(7, 7)]
    [InlineData(0, 1)]
    public void Load_TooBigOrSingleRow_FallsBack(int c, int r)
    {
        using var t = new TempDir();
        var p = new Paths(t.Path); p.EnsureDirs();
        File.WriteAllText(p.ConfigFile, "{\"PreviewGrid\":{\"Columns\":" + c + ",\"Rows\":" + r + "}}");
        Assert.Equal(new GridSize(2, 2), Store.Load(p).PreviewGrid);
    }

    [Fact]
    public void RoundTrip()
    {
        using var t = new TempDir();
        var p = new Paths(t.Path); p.EnsureDirs();
        Store.Save(new Config { PreviewGrid = new GridSize(3, 3) }, p);
        Assert.Equal(new GridSize(3, 3), Store.Load(p).PreviewGrid);
    }
}

public class PreviewSpacingTests
{
    [Theory]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(6, 6)]
    [InlineData(4, 2)]
    public void IconsAndGapsFillBox_EvenMargins(int c, int r)
    {
        var (icon, gap, pad) = PanelLayout.PreviewSpacing(new GridSize(c, r));
        int n = Math.Max(c, r);
        Assert.Equal(PanelLayout.Default.BoxSize, pad * 2 + n * icon + (n - 1) * gap, 3);
        Assert.True(pad >= gap); // 가장자리 여백이 아이콘 사이보다 좁지 않다
    }

    [Fact]
    public void BiggerGrid_SmallerGapsAndMargins()
    {
        var s2 = PanelLayout.PreviewSpacing(new GridSize(2, 2));
        var s4 = PanelLayout.PreviewSpacing(new GridSize(4, 4));
        Assert.True(s4.Gap < s2.Gap);
        Assert.True(s4.Pad < s2.Pad);
    }
}

public class WholeRowsTests
{
    [Fact]
    public void Viewport_HoldsExactlyWholeRows()
    {
        var l = PanelLayout.Default;
        Assert.Equal(4 * l.TileHeight + 3 * l.Gap, PanelLayout.GroupViewport(4, 10000));
        Assert.Equal(4 * l.ItemHeight, PanelLayout.ItemsViewport(4, 10000));
    }

    [Fact]
    public void Viewport_TooTall_ShowsFewerWholeRows()
    {
        var l = PanelLayout.Default;
        Assert.Equal(2 * l.ItemHeight, PanelLayout.ItemsViewport(30, 2.5 * l.ItemHeight));
        Assert.Equal(2 * l.TileHeight + l.Gap, PanelLayout.GroupViewport(30, 2.9 * l.TileHeight));
        Assert.Equal(l.ItemHeight, PanelLayout.ItemsViewport(3, 1)); // 최소 한 행
    }
}
