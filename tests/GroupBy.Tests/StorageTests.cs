using Xunit;

namespace GroupBy.Tests;

/// <summary>저장소: 그룹마다 저장소 안에 폴더를 만들고, 옛 목록 그룹을 폴더 그룹으로 바꾼다.</summary>
public class StorageTests
{
    static bool MakeLink(string lnk, string target)
    {
        File.WriteAllText(lnk, "바로 가기: " + target);
        return true;
    }

    [Fact]
    public void NewGroupPath_InsideStorage_SafeAndUnique()
    {
        using var t = new TempDir();
        Assert.Equal(Path.Combine(t.Path, "영화"), Storage.NewGroupPath(t.Path, "영화"));
        Assert.Equal(Path.Combine(t.Path, "a_b"), Storage.NewGroupPath(t.Path, "a/b"));
        Directory.CreateDirectory(Path.Combine(t.Path, "영화"));
        Assert.Equal(Path.Combine(t.Path, "영화 (2)"), Storage.NewGroupPath(t.Path, "영화"));
    }

    [Theory]
    [InlineData(@"C:\바탕\Word.lnk", true)]
    [InlineData(@"C:\바탕\폴더", true)]
    [InlineData(@"C:\바탕\폴더\", true)]
    [InlineData(@"c:\바탕\Word.lnk", true)]
    [InlineData(@"C:\바탕\폴더\안쪽.txt", false)]
    [InlineData(@"C:\문서\a.txt", false)]
    [InlineData(@"C:\바탕", false)]
    public void IsOnDesktop(string path, bool expected) =>
        Assert.Equal(expected, Storage.IsOnDesktop(path, new[] { @"C:\바탕", @"C:\공용" }));

    [Theory]
    [InlineData(@"C:\바탕\Word.lnk", DropAction.Transfer)] // 바탕화면을 비우기 위해 옮긴다
    [InlineData(@"C:\바탕\사이트.url", DropAction.Transfer)]
    [InlineData(@"C:\문서\Word.lnk", DropAction.CopyAsIs)]
    [InlineData(@"C:\바탕\게임.exe", DropAction.Shortcut)]
    public void Classify_ShortcutOnDesktop_Moves(string path, DropAction expected) =>
        Assert.Equal(expected, FolderOps.Classify(path, @"C:\저장소\그룹", new[] { @"C:\바탕" }));

    // ───────── 옛 목록 그룹 바꾸기 ─────────
    sealed class Scene : IDisposable
    {
        readonly TempDir _t = new();
        public string Desktop, Other, Store;
        public Group G = new() { Name = "office" };
        public Scene()
        {
            Desktop = Directory.CreateDirectory(Path.Combine(_t.Path, "desktop")).FullName;
            Other = Directory.CreateDirectory(Path.Combine(_t.Path, "other")).FullName;
            Store = Path.Combine(_t.Path, "store");
        }
        public string Put(string dir, string name)
        {
            var p = Path.Combine(dir, name);
            File.WriteAllText(p, "내용");
            return p;
        }
        public ConvertResult Run() => Storage.Convert(G, Store, new[] { Desktop }, MakeLink);
        public void Dispose() => _t.Dispose();
    }

    [Fact]
    public void Convert_BecomesFolderGroupInStorage()
    {
        using var s = new Scene();
        s.Run();
        Assert.True(s.G.IsFolder);
        Assert.Equal(Path.Combine(s.Store, "office"), s.G.FolderPath);
        Assert.True(Directory.Exists(s.G.FolderPath));
        Assert.Empty(s.G.Items);
    }

    [Fact]
    public void Convert_DesktopFile_IsMoved_AndRecordedForUndo()
    {
        using var s = new Scene();
        var lnk = s.Put(s.Desktop, "Word.lnk");
        s.G.Items.Add(new Item { Name = "Word", Target = lnk, Kind = "app" });

        var r = s.Run();

        Assert.False(File.Exists(lnk));
        var moved = Path.Combine(s.G.FolderPath, "Word.lnk");
        Assert.Equal("내용", File.ReadAllText(moved));
        var e = Assert.Single(r.Moved);
        Assert.Equal(lnk, e.From);
        Assert.Equal(moved, e.To);
        Assert.Empty(r.Failed);
    }

    [Fact]
    public void Convert_FileElsewhere_StaysPut_GetsShortcut()
    {
        using var s = new Scene();
        var doc = s.Put(s.Other, "보고서.docx");
        s.G.Items.Add(new Item { Name = "보고서.docx", Target = doc, Kind = "file" });

        var r = s.Run();

        Assert.True(File.Exists(doc));
        Assert.Contains(doc, File.ReadAllText(Path.Combine(s.G.FolderPath, "보고서.docx.lnk")));
        Assert.Empty(r.Moved);
    }

    [Fact]
    public void Convert_ProgramOnDesktop_NotMoved_GetsShortcut()
    {
        using var s = new Scene();
        var exe = s.Put(s.Desktop, "게임.exe");
        s.G.Items.Add(new Item { Name = "게임", Target = exe, Kind = "app" });

        var r = s.Run();

        Assert.True(File.Exists(exe));
        Assert.True(File.Exists(Path.Combine(s.G.FolderPath, "게임.lnk")));
        Assert.Empty(r.Moved);
    }

    [Fact]
    public void Convert_ShortcutElsewhere_IsCopied()
    {
        using var s = new Scene();
        var lnk = s.Put(s.Other, "앱.lnk");
        s.G.Items.Add(new Item { Name = "앱", Target = lnk, Kind = "app" });

        s.Run();

        Assert.True(File.Exists(lnk));
        Assert.Equal("내용", File.ReadAllText(Path.Combine(s.G.FolderPath, "앱.lnk")));
    }

    [Fact]
    public void Convert_Site_BecomesUrlFile()
    {
        using var s = new Scene();
        s.G.Items.Add(new Item { Name = "유튜브", Target = "https://www.youtube.com/", Kind = "url" });

        s.Run();

        Assert.Contains("URL=https://www.youtube.com/", File.ReadAllText(Path.Combine(s.G.FolderPath, "유튜브.url")));
    }

    [Fact]
    public void Convert_MissingSource_ReportedByName_OthersStillDone()
    {
        using var s = new Scene();
        var lnk = s.Put(s.Desktop, "Word.lnk");
        s.G.Items.Add(new Item { Name = "없는 파일", Target = Path.Combine(s.Desktop, "없음.lnk"), Kind = "app" });
        s.G.Items.Add(new Item { Name = "Word", Target = lnk, Kind = "app" });

        var r = s.Run();

        Assert.Contains(r.Failed, f => f.Contains("없는 파일"));
        Assert.True(File.Exists(Path.Combine(s.G.FolderPath, "Word.lnk")));
    }

    [Fact]
    public void Convert_ShortcutFails_ReportedByName_OriginalUntouched()
    {
        using var s = new Scene();
        var doc = s.Put(s.Other, "보고서.docx");
        s.G.Items.Add(new Item { Name = "보고서", Target = doc, Kind = "file" });

        var r = Storage.Convert(s.G, s.Store, new[] { s.Desktop }, (_, _) => false);

        Assert.Contains(r.Failed, f => f.Contains("보고서"));
        Assert.True(File.Exists(doc));
    }

    [Fact]
    public void Convert_SameGroupNameInStorage_UsesNewFolder_NoOverwrite()
    {
        using var s = new Scene();
        var old = Directory.CreateDirectory(Path.Combine(s.Store, "office")).FullName;
        File.WriteAllText(Path.Combine(old, "기존.txt"), "기존");

        s.Run();

        Assert.Equal(Path.Combine(s.Store, "office (2)"), s.G.FolderPath);
        Assert.True(File.Exists(Path.Combine(old, "기존.txt")));
    }

    [Fact]
    public void StoragePath_SurvivesSaveAndLoad()
    {
        using var t = new TempDir();
        var p = new Paths(t.Path);
        p.EnsureDirs();
        Store.Save(new Config { StoragePath = @"D:\저장소" }, p);
        Assert.Equal(@"D:\저장소", Store.Load(p, out _).StoragePath);
    }
}
