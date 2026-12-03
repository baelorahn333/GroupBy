using System.Text.Json;
using Xunit;

namespace GroupBy.Tests;

/// <summary>폴더 그룹의 아이콘 순서, 끌기 중 자동 스크롤, 한 줄 최대 아이콘 수.</summary>
public class ItemOrderTests
{
    static readonly string[] Paths3 = { @"C:\g\a.txt", @"C:\g\b.txt", @"C:\g\c.txt" };

    [Fact]
    public void Sort_NoSavedOrder_KeepsListOrder() =>
        Assert.Equal(Paths3, ItemOrder.Sort(Paths3, null));

    [Fact]
    public void Sort_SavedOrderFirst_ThenNewFilesInListOrder()
    {
        var sorted = ItemOrder.Sort(new[] { @"C:\g\a.txt", @"C:\g\b.txt", @"C:\g\new.txt", @"C:\g\c.txt" }, new List<string> { "c.txt", "a.txt" });

        Assert.Equal(new[] { @"C:\g\c.txt", @"C:\g\a.txt", @"C:\g\b.txt", @"C:\g\new.txt" }, sorted);
    }

    [Fact]
    public void Sort_DeletedFilesIgnored_CaseInsensitive()
    {
        var sorted = ItemOrder.Sort(new[] { @"C:\g\A.txt", @"C:\g\b.txt" }, new List<string> { "지운 파일.txt", "b.txt", "a.TXT" });

        Assert.Equal(new[] { @"C:\g\b.txt", @"C:\g\A.txt" }, sorted);
    }

    [Theory]
    [InlineData(0, 2, "b.txt", "c.txt", "a.txt")]
    [InlineData(2, 0, "c.txt", "a.txt", "b.txt")]
    [InlineData(0, 1, "b.txt", "a.txt", "c.txt")]
    public void Move_TakesTargetPlace(int from, int to, string first, string second, string third)
    {
        var list = Paths3.ToList();

        Assert.True(ItemOrder.Move(list, Paths3[from], Paths3[to]));

        Assert.Equal(new[] { first, second, third }, list.Select(Path.GetFileName));
    }

    [Fact]
    public void Move_SameOrUnknown_False()
    {
        var list = Paths3.ToList();
        Assert.False(ItemOrder.Move(list, Paths3[0], Paths3[0]));
        Assert.False(ItemOrder.Move(list, @"C:\g\없음.txt", Paths3[0]));
        Assert.False(ItemOrder.Move(list, Paths3[0], @"C:\g\없음.txt"));
        Assert.Equal(Paths3, list);
    }

    [Fact]
    public void Names_AreFileNamesOnly_SoFolderRenameKeepsOrder() =>
        Assert.Equal(new[] { "a.txt", "b.txt", "c.txt" }, ItemOrder.Names(Paths3));

    [Fact]
    public void Group_OrderIsSavedInConfig()
    {
        var g = new Group { ItemOrder = new List<string> { "b.txt", "a.txt" } };

        var back = JsonSerializer.Deserialize<Group>(JsonSerializer.Serialize(g));

        Assert.Equal(g.ItemOrder, back!.ItemOrder);
    }

    // ───────── 끌기 중 자동 스크롤 ─────────
    [Theory]
    [InlineData(10, -1)]    // 위쪽 가장자리
    [InlineData(-20, -1)]   // 살짝 위로 벗어남
    [InlineData(-200, 0)]   // 패널에서 멀리 벗어남
    [InlineData(100, 0)]    // 가운데
    [InlineData(190, 1)]    // 아래쪽 가장자리
    [InlineData(220, 1)]    // 살짝 아래로 벗어남
    [InlineData(500, 0)]
    public void DragScroll_ByEdge(double y, int expected) =>
        Assert.Equal(expected, PanelLayout.DragScrollDirection(y, 200));

    [Theory]
    [InlineData(40, 0)]   // 한 행만 보일 때 가운데에서는 스크롤하지 않아 옆으로 옮길 수 있다
    [InlineData(25, 0)]
    [InlineData(56, 0)]
    [InlineData(5, -1)]
    [InlineData(76, 1)]
    public void DragScroll_OneRowViewport_LeavesRoomToReorder(double y, int expected) =>
        Assert.Equal(expected, PanelLayout.DragScrollDirection(y, 81));

    [Fact]
    public void Load_CleansEmptyNamesInOrder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "GroupByTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var p = new Paths(dir);
            File.WriteAllText(p.ConfigFile, "{\"Groups\":[{\"Name\":\"g\",\"Kind\":\"folder\",\"FolderPath\":\"C:\\\\a\",\"ItemOrder\":[null,\"a.txt\",\"\"]}]}");
            var order = Assert.Single(Store.Load(p).Groups).ItemOrder;
            Assert.Equal(new[] { "a.txt" }, order);
        }
        finally { Directory.Delete(dir, true); }
    }

    // ───────── 한 줄 최대 아이콘 수 ─────────
    [Theory]
    [InlineData(10, 5, 12, 5)]
    [InlineData(3, 5, 12, 3)]
    [InlineData(10, 8, 6, 6)]
    [InlineData(20, 0, 7, 7)]
    public void ItemSingleRow_LimitsColumns(int items, int limit, int screen, int expected)
    {
        var c = new Config { ItemGrid = GridSize.SingleRow, ItemSingleRowMax = limit };
        Assert.Equal(expected, c.ItemColumnsFor(items, screen));
    }

    [Fact]
    public void ItemLimit_IgnoredForOtherGrids()
    {
        var c = new Config { ItemGrid = new GridSize(4, 2), ItemSingleRowMax = 2 };
        Assert.Equal(4, c.ItemColumnsFor(10, 12));
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(1, 0)]
    [InlineData(99, 0)]
    public void Load_NormalizesItemLimit(int stored, int expected)
    {
        var dir = Path.Combine(Path.GetTempPath(), "GroupByTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var p = new Paths(dir);
            File.WriteAllText(p.ConfigFile, "{\"ItemSingleRowMax\":" + stored + "}");
            Assert.Equal(expected, Store.Load(p).ItemSingleRowMax);
        }
        finally { Directory.Delete(dir, true); }
    }
}
