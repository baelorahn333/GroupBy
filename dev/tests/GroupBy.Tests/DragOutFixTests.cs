using System.Text.Json;
using Xunit;

namespace GroupBy.Tests;

/// <summary>재검토 지적 사항: 끌어내기 대상 폴더 찾기, 창 폭, 실행 취소.</summary>
public class DragOutFixTests
{
    static DropNode Node(string cls, bool isItem = false, string? name = null) => new(isItem, cls, name);

    // ───────── 놓은 위치 ─────────
    [Fact]
    public void ItemInFileList_ReturnsItsName()
    {
        var chain = new[] { Node("", false, "이름 칸"), Node("UIItem", true, "영화"), Node("UIItemsView"), Node("CabinetWClass") };
        Assert.True(DropResolve.TryFindItem(chain, out var name));
        Assert.Equal("영화", name);
    }

    [Fact]
    public void BlankFileListArea_IsCurrentFolder()
    {
        Assert.True(DropResolve.TryFindItem(new[] { Node("UIItemsView"), Node("CabinetWClass") }, out var name));
        Assert.Null(name);
    }

    [Fact]
    public void DesktopIcon_ReturnsItsName()
    {
        Assert.True(DropResolve.TryFindItem(new[] { Node("", true, "폴더"), Node("SysListView32") }, out var name));
        Assert.Equal("폴더", name);
    }

    [Theory]
    [InlineData("SysTreeView32")] // 왼쪽 탐색 창
    [InlineData("Microsoft.UI.Content.DesktopChildSiteBridge")] // 주소 표시줄·도구 모음
    [InlineData("")]
    public void OutsideFileList_IsRefused(string cls)
    {
        var chain = new[] { Node(cls, true, "문서"), Node("ShellTabWindowClass"), Node("CabinetWClass") };
        Assert.False(DropResolve.TryFindItem(chain, out _));
    }

    [Fact]
    public void NoElement_IsRefused() => Assert.False(DropResolve.TryFindItem(Array.Empty<DropNode>(), out _));

    // ───────── 활성 탭 ─────────
    [Fact]
    public void ActiveTab_PicksMatchingTab()
    {
        var tabs = new (long, string?)[] { (1, @"C:\보고서"), (2, @"C:\보고서 2024") };
        Assert.Equal(@"C:\보고서 2024", DropResolve.ActiveTabPath(tabs, 2));
    }

    [Fact]
    public void ActiveTab_NotFileSystem_IsRefused_NotOtherTab()
    {
        var tabs = new (long, string?)[] { (1, @"C:\보고서"), (2, null) };
        Assert.Null(DropResolve.ActiveTabPath(tabs, 2));
    }

    [Fact]
    public void ActiveTab_Unknown_WithSeveralTabs_IsRefused()
    {
        var tabs = new (long, string?)[] { (1, @"C:\a"), (2, @"C:\b") };
        Assert.Null(DropResolve.ActiveTabPath(tabs, 0));
    }

    [Fact]
    public void ActiveTab_SingleTab_NeedsNoMatch() =>
        Assert.Equal(@"C:\a", DropResolve.ActiveTabPath(new (long, string?)[] { (1, @"C:\a") }, 0));

    [Fact]
    public void ActiveTab_None_IsRefused() =>
        Assert.Null(DropResolve.ActiveTabPath(Array.Empty<(long, string?)>(), 0));

    // ───────── 대상 폴더 이름 ─────────
    [Fact]
    public void DropTarget_RootedName_StaysInCurrent()
    {
        using var t = new TempDir();
        using var other = new TempDir();
        Assert.Equal(t.Path, FolderOps.DropTarget(t.Path, other.Path));
    }

    [Theory]
    [InlineData(@"하위\안쪽")]
    [InlineData("..")]
    [InlineData(@"..\밖")]
    public void DropTarget_NameWithPathParts_StaysInCurrent(string name)
    {
        using var t = new TempDir();
        Directory.CreateDirectory(Path.Combine(t.Path, "하위", "안쪽"));
        Directory.CreateDirectory(Path.Combine(t.Path, "..", "밖"));
        try { Assert.Equal(t.Path, FolderOps.DropTarget(t.Path, name)); }
        finally { Directory.Delete(Path.Combine(t.Path, "..", "밖")); }
    }

    [Fact]
    public void DropTarget_FileWithHiddenExtension_NotMistakenForSameNamedFolder()
    {
        using var t = new TempDir();
        Directory.CreateDirectory(Path.Combine(t.Path, "보고서"));
        File.WriteAllText(Path.Combine(t.Path, "보고서.docx"), "x");
        Assert.Equal(t.Path, FolderOps.DropTarget(t.Path, "보고서"));
    }

    [Fact]
    public void DropTarget_FolderWithDotInName_NotConfusedByOtherFile()
    {
        using var t = new TempDir();
        var sub = Directory.CreateDirectory(Path.Combine(t.Path, "a")).FullName;
        File.WriteAllText(Path.Combine(t.Path, "a.b.txt"), "x");
        Assert.Equal(sub, FolderOps.DropTarget(t.Path, "a"));
    }

    // ───────── 창 폭 ─────────
    [Fact]
    public void MaxColumns_LeaveRoomForScreenMargin()
    {
        for (int screen = 500; screen <= 4000; screen++)
        {
            Assert.True(PanelLayout.GroupWidth(PanelLayout.MaxGroupColumns(screen)) + PanelLayout.ScreenMargin * 2 <= screen, $"그룹 {screen}");
            Assert.True(PanelLayout.ItemsWidth(PanelLayout.MaxItemColumns(screen)) + PanelLayout.ScreenMargin * 2 <= screen, $"항목 {screen}");
        }
    }

    // ───────── 실행 취소 ─────────
    static (Config Cfg, Group G, Item It) ListGroup(string target)
    {
        var it = new Item { Name = "항목", Target = target, Kind = "file" };
        var g = new Group { Name = "그룹" };
        g.Items.Add(new Item { Name = "앞" });
        var cfg = new Config();
        cfg.Groups.Add(g);
        return (cfg, g, it);
    }

    [Fact]
    public void Entry_WithGroupInfo_SurvivesRestart()
    {
        using var t = new TempDir();
        var file = Path.Combine(t.Path, "undo.json");
        var (_, g, it) = ListGroup(@"C:\a.txt");
        new UndoLog(file).Add(new UndoEntry(@"C:\a.txt", @"D:\a.txt", DateTime.Now) { GroupId = g.Id, ItemIndex = 1, Item = it, Created = true });

        var back = new UndoLog(file).Entries[0];
        Assert.Equal(g.Id, back.GroupId);
        Assert.Equal(1, back.ItemIndex);
        Assert.Equal(@"C:\a.txt", back.Item!.Target);
        Assert.True(back.Created);
    }

    [Fact]
    public void Entry_FromOldFile_HasNoGroupInfo()
    {
        using var t = new TempDir();
        var file = Path.Combine(t.Path, "undo.json");
        File.WriteAllText(file, JsonSerializer.Serialize(new[] { new { From = "a", To = "b", At = DateTime.Now } }));
        var e = new UndoLog(file).Entries[0];
        Assert.Null(e.Item);
        Assert.False(e.Created);
    }

    [Fact]
    public void RestoreItem_PutsItemBackAtItsPlace()
    {
        var (cfg, g, it) = ListGroup(@"C:\a.txt");
        var e = new UndoEntry(@"C:\a.txt", @"D:\a.txt", DateTime.Now) { GroupId = g.Id, ItemIndex = 0, Item = it };
        Assert.True(UndoLog.RestoreItem(cfg, e, @"C:\a.txt"));
        Assert.Same(it, g.Items[0]);
    }

    [Fact]
    public void RestoreItem_IndexPastEnd_GoesLast()
    {
        var (cfg, g, it) = ListGroup(@"C:\a.txt");
        var e = new UndoEntry(@"C:\a.txt", @"D:\a.txt", DateTime.Now) { GroupId = g.Id, ItemIndex = 9, Item = it };
        Assert.True(UndoLog.RestoreItem(cfg, e, @"C:\a.txt"));
        Assert.Same(it, g.Items[^1]);
    }

    [Fact]
    public void RestoreItem_FileCameBackUnderNewName_PointsAtThatFile()
    {
        var (cfg, g, it) = ListGroup(@"C:\a.txt");
        var e = new UndoEntry(@"C:\a.txt", @"D:\a.txt", DateTime.Now) { GroupId = g.Id, ItemIndex = 1, Item = it };
        Assert.True(UndoLog.RestoreItem(cfg, e, @"C:\a (2).txt"));
        Assert.Equal(@"C:\a (2).txt", g.Items[1].Target);
    }

    [Fact]
    public void RestoreItem_CreatedFromSite_KeepsSiteAddress()
    {
        var site = new Item { Name = "사이트", Target = "https://example.com/", Kind = "url" };
        var (cfg, g, _) = ListGroup("x");
        var e = new UndoEntry("", @"D:\사이트.url", DateTime.Now) { GroupId = g.Id, ItemIndex = 1, Item = site, Created = true };
        Assert.True(UndoLog.RestoreItem(cfg, e, ""));
        Assert.Equal("https://example.com/", g.Items[1].Target);
    }

    [Fact]
    public void RestoreItem_GroupGone_ReportsFalse()
    {
        var (cfg, _, it) = ListGroup(@"C:\a.txt");
        var e = new UndoEntry(@"C:\a.txt", @"D:\a.txt", DateTime.Now) { GroupId = "없음", Item = it };
        Assert.False(UndoLog.HasGroup(cfg, e));
        Assert.False(UndoLog.RestoreItem(cfg, e, @"C:\a.txt"));
    }

    [Fact]
    public void Undo_Created_RecyclesFileInsteadOfMovingToTemp()
    {
        using var t = new TempDir();
        var made = Path.Combine(t.Path, "사이트.url");
        File.WriteAllText(made, "x");
        var log = new UndoLog(Path.Combine(t.Path, "undo.json"));
        var e = new UndoEntry(Path.Combine(t.Path, "temp", "사이트.url"), made, DateTime.Now) { Created = true };
        log.Add(e);
        string? recycled = null;

        var r = log.Undo(e, p => { recycled = p; return null; });

        Assert.True(r.Ok);
        Assert.Equal(made, recycled);
        Assert.False(Directory.Exists(Path.Combine(t.Path, "temp")));
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Undo_Created_RecycleFails_KeepsEntry()
    {
        using var t = new TempDir();
        var made = Path.Combine(t.Path, "사이트.url");
        File.WriteAllText(made, "x");
        var log = new UndoLog(Path.Combine(t.Path, "undo.json"));
        var e = new UndoEntry("", made, DateTime.Now) { Created = true };
        log.Add(e);

        var r = log.Undo(e, p => "취소되었습니다.");

        Assert.False(r.Ok);
        Assert.Equal("취소되었습니다.", r.Error);
        Assert.Single(log.Entries);
    }

    [Fact]
    public void Undo_Created_NoRecycler_NeverDeletes()
    {
        using var t = new TempDir();
        var made = Path.Combine(t.Path, "사이트.url");
        File.WriteAllText(made, "x");
        var log = new UndoLog(Path.Combine(t.Path, "undo.json"));
        var e = new UndoEntry("", made, DateTime.Now) { Created = true };
        log.Add(e);

        Assert.False(log.Undo(e).Ok);
        Assert.True(File.Exists(made));
    }

    [Fact]
    public void Undo_Created_FileAlreadyGone_StillSucceeds()
    {
        using var t = new TempDir();
        var log = new UndoLog(Path.Combine(t.Path, "undo.json"));
        var e = new UndoEntry("", Path.Combine(t.Path, "없음.url"), DateTime.Now) { Created = true };
        log.Add(e);
        Assert.True(log.Undo(e, p => "불리면 안 됨").Ok);
    }

    [Fact]
    public void IsTemp_OnlyInsideTempFolder()
    {
        Assert.True(DragOut.IsTemp(@"C:\Temp\GroupByDrag\a.url", @"C:\Temp\GroupByDrag"));
        Assert.False(DragOut.IsTemp(@"C:\Temp\GroupByDrag2\a.url", @"C:\Temp\GroupByDrag"));
        Assert.False(DragOut.IsTemp(@"C:\문서\a.url", @"C:\Temp\GroupByDrag"));
    }
}
