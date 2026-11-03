using Xunit;

namespace GroupBy.Tests;

/// <summary>v0.2 코드 검토에서 나온 문제들.</summary>
[Collection("FolderOps")]
public class ReviewV02Tests : IDisposable
{
    static IOException NotSameDevice() => new("다른 드라이브", unchecked((int)0x80070011));

    public void Dispose()
    {
        FolderOps.DirectoryMove = Directory.Move;
        FolderOps.BeforeSourceDelete = _ => { };
        FolderOps.FileMove = File.Move;
    }

    static bool MakeLink(string lnk, string target)
    {
        File.WriteAllText(lnk, "바로 가기: " + target);
        return true;
    }

    // ───────── C1: 옮기는 동안 들어온 파일을 지우지 않는다 ─────────
    [Fact]
    public void CrossDriveMove_FileAddedDuringCopy_IsKept_AndReported()
    {
        using var t = new TempDir();
        var src = Directory.CreateDirectory(Path.Combine(t.Path, "그룹")).FullName;
        File.WriteAllText(Path.Combine(src, "처음.txt"), "x");
        var late = Path.Combine(src, "나중.txt");
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();
        FolderOps.BeforeSourceDelete = _ => File.WriteAllText(late, "새 파일");

        var r = FolderOps.Transfer(src, Path.Combine(t.Path, "USB"), TransferMode.Move, null);

        Assert.True(r.Ok);
        Assert.Equal(FolderOps.WarnSourceLeft, r.Error);
        Assert.Equal("새 파일", File.ReadAllText(late));
        Assert.False(File.Exists(Path.Combine(src, "처음.txt")));
    }

    [Fact]
    public void CrossDriveMove_NewFolderAddedDuringCopy_IsKept()
    {
        using var t = new TempDir();
        var src = Directory.CreateDirectory(Path.Combine(t.Path, "그룹")).FullName;
        Directory.CreateDirectory(Path.Combine(src, "안쪽"));
        File.WriteAllText(Path.Combine(src, "안쪽", "a.txt"), "x");
        var late = Path.Combine(src, "안쪽", "나중.txt");
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();
        FolderOps.BeforeSourceDelete = _ => File.WriteAllText(late, "새 파일");

        var r = FolderOps.Transfer(src, Path.Combine(t.Path, "USB"), TransferMode.Move, null);

        Assert.Equal(FolderOps.WarnSourceLeft, r.Error);
        Assert.True(File.Exists(late));
    }

    [Fact]
    public void CrossDriveMove_NothingAdded_RemovesWholeSource_IncludingReadOnly()
    {
        using var t = new TempDir();
        var src = Directory.CreateDirectory(Path.Combine(t.Path, "그룹")).FullName;
        Directory.CreateDirectory(Path.Combine(src, "빈 폴더"));
        var ro = Path.Combine(src, "읽기전용.txt");
        File.WriteAllText(ro, "x");
        File.SetAttributes(ro, FileAttributes.ReadOnly);
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();

        var r = FolderOps.Transfer(src, Path.Combine(t.Path, "USB"), TransferMode.Move, null);

        Assert.Equal("", r.Error);
        Assert.False(Directory.Exists(src));
        Assert.True(Directory.Exists(Path.Combine(r.Dest, "빈 폴더")));
        File.SetAttributes(Path.Combine(r.Dest, "읽기전용.txt"), FileAttributes.Normal);
    }

    // ───────── I1: 변환 실패 항목을 잃지 않는다 ─────────
    sealed class Scene : IDisposable
    {
        readonly TempDir _t = new();
        public string Desktop, Other, Store;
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
        public void Dispose() => _t.Dispose();
    }

    [Fact]
    public void Convert_MissingTarget_StillGetsShortcut_ForReconnecting()
    {
        using var s = new Scene();
        var g = new Group { Name = "g" };
        g.Items.Add(new Item { Name = "외장", Target = @"X:\외장\사진.jpg", Kind = "file" });

        var r = Storage.Convert(g, s.Store, new[] { s.Desktop }, MakeLink);

        Assert.Contains(@"X:\외장\사진.jpg", File.ReadAllText(Path.Combine(g.FolderPath, "사진.jpg.lnk")));
        Assert.Contains(r.Failed, f => f.Contains("외장"));
    }

    [Fact]
    public void Convert_CannotAddItem_KeepsItsAddressInTextFile()
    {
        using var s = new Scene();
        var doc = s.Put(s.Other, "보고서.docx");
        var g = new Group { Name = "g" };
        g.Items.Add(new Item { Name = "보고서", Target = doc, Kind = "file" });
        g.Items.Add(new Item { Name = "사이트", Target = "https://example.com/", Kind = "url" });

        // 바로 가기 실패, 그리고 같은 이름의 .url 자리를 폴더로 막아 사이트 쓰기도 실패시킨다
        var r = Storage.Convert(g, s.Store, new[] { s.Desktop }, (_, _) => false);

        var record = File.ReadAllText(Path.Combine(g.FolderPath, Storage.FailedListName));
        Assert.Contains(doc, record);
        Assert.Contains(r.Failed, f => f.Contains("보고서"));
    }

    [Fact]
    public void Convert_AllAdded_NoRecordFile()
    {
        using var s = new Scene();
        var g = new Group { Name = "g" };
        g.Items.Add(new Item { Name = "사이트", Target = "https://example.com/", Kind = "url" });

        Storage.Convert(g, s.Store, new[] { s.Desktop }, MakeLink);

        Assert.False(File.Exists(Path.Combine(g.FolderPath, Storage.FailedListName)));
    }

    // ───────── I2: 권한이 없는 바탕화면 바로 가기는 복사한다 ─────────
    [Fact]
    public void DesktopShortcut_MoveDenied_FallsBackToCopy_OriginalStays()
    {
        using var s = new Scene();
        var lnk = s.Put(s.Desktop, "Chrome.lnk");
        var dest = Directory.CreateDirectory(Path.Combine(s.Other, "g")).FullName;
        FolderOps.FileMove = (_, _) => throw new UnauthorizedAccessException();

        var r = Storage.TransferFromDesktop(lnk, dest);

        Assert.True(r.Ok);
        Assert.Equal(Storage.NoteCopiedInstead, r.Error);
        Assert.True(File.Exists(lnk));
        Assert.True(File.Exists(Path.Combine(dest, "Chrome.lnk")));
    }

    [Fact]
    public void RegularFile_MoveDenied_StillFails_NoCopy()
    {
        using var s = new Scene();
        var doc = s.Put(s.Desktop, "보고서.docx");
        var dest = Directory.CreateDirectory(Path.Combine(s.Other, "g")).FullName;
        FolderOps.FileMove = (_, _) => throw new UnauthorizedAccessException();

        var r = Storage.TransferFromDesktop(doc, dest);

        Assert.False(r.Ok);
        Assert.False(File.Exists(Path.Combine(dest, "보고서.docx")));
    }

    [Fact]
    public void Convert_ShortcutMoveDenied_NotRecordedAsMove_ButInGroup()
    {
        using var s = new Scene();
        var lnk = s.Put(s.Desktop, "Chrome.lnk");
        var g = new Group { Name = "g" };
        g.Items.Add(new Item { Name = "Chrome", Target = lnk, Kind = "app" });
        FolderOps.FileMove = (_, _) => throw new UnauthorizedAccessException();

        var r = Storage.Convert(g, s.Store, new[] { s.Desktop }, MakeLink);

        Assert.Empty(r.Moved);
        Assert.True(File.Exists(lnk));
        Assert.True(File.Exists(Path.Combine(g.FolderPath, "Chrome.lnk")));
    }

    [Fact]
    public void Convert_RegularFileMoveDenied_FallsBackToShortcut()
    {
        using var s = new Scene();
        var doc = s.Put(s.Desktop, "보고서.docx");
        var g = new Group { Name = "g" };
        g.Items.Add(new Item { Name = "보고서.docx", Target = doc, Kind = "file" });
        FolderOps.FileMove = (_, _) => throw new UnauthorizedAccessException();

        Storage.Convert(g, s.Store, new[] { s.Desktop }, MakeLink);

        Assert.True(File.Exists(doc));
        Assert.Contains(doc, File.ReadAllText(Path.Combine(g.FolderPath, "보고서.docx.lnk")));
    }

    // ───────── I3: 두 그룹이 같은 파일을 가리켜도 잃지 않는다 ─────────
    [Fact]
    public void SameFileInTwoGroups_SecondGetsShortcutToNewPlace()
    {
        using var s = new Scene();
        var lnk = s.Put(s.Desktop, "Word.lnk");
        var a = new Group { Name = "a" };
        a.Items.Add(new Item { Name = "Word", Target = lnk, Kind = "app" });
        var b = new Group { Name = "b" };
        b.Items.Add(new Item { Name = "Word", Target = lnk, Kind = "app" });
        var moved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var ra = Storage.ConvertItems("a", a.Items.ToList(), s.Store, new[] { s.Desktop }, MakeLink, moved);
        var rb = Storage.ConvertItems("b", b.Items.ToList(), s.Store, new[] { s.Desktop }, MakeLink, moved);

        var newPlace = Path.Combine(ra.Folder, "Word.lnk");
        Assert.True(File.Exists(newPlace));
        Assert.Contains(newPlace, File.ReadAllText(Path.Combine(rb.Folder, "Word.lnk")));
        Assert.Empty(rb.Failed);
    }

    [Fact]
    public void ItemInsideMovedFolder_FollowsIt()
    {
        var moved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [@"C:\바탕\자료"] = @"D:\저장\g\자료" };
        Assert.Equal(@"D:\저장\g\자료\안쪽\a.txt", Storage.Resolve(@"c:\바탕\자료\안쪽\a.txt", moved));
        Assert.Equal(@"D:\저장\g\자료", Storage.Resolve(@"C:\바탕\자료", moved));
        Assert.Null(Storage.Resolve(@"C:\바탕\자료2\a.txt", moved));
    }

    [Fact]
    public void FolderGroupOnMovedFolder_IsRelinked()
    {
        var cfg = new Config();
        var g = new Group { Kind = "folder", FolderPath = @"C:\바탕\자료" };
        var other = new Group { Kind = "folder", FolderPath = @"C:\다른" };
        cfg.Groups.Add(g);
        cfg.Groups.Add(other);

        Storage.RelinkMoved(cfg, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [@"C:\바탕\자료"] = @"D:\저장\자료" });

        Assert.Equal(@"D:\저장\자료", g.FolderPath);
        Assert.Equal(@"C:\다른", other.FolderPath);
    }

    // ───────── I4: 변환 중 그룹을 건드리지 않는다 ─────────
    [Fact]
    public void ConvertItems_LeavesGroupUntouched_UntilApply()
    {
        using var s = new Scene();
        var g = new Group { Name = "g" };
        g.Items.Add(new Item { Name = "사이트", Target = "https://example.com/", Kind = "url" });
        var r = Storage.ConvertItems("g", g.Items.ToList(), s.Store, new[] { s.Desktop }, MakeLink, new(StringComparer.OrdinalIgnoreCase));

        Assert.False(g.IsFolder);
        Assert.Single(g.Items);

        Storage.Apply(g, r);

        Assert.True(g.IsFolder);
        Assert.Equal(r.Folder, g.FolderPath);
        Assert.Empty(g.Items);
    }

    [Fact]
    public void ConvertItems_ReportsEachMoveAsItHappens()
    {
        using var s = new Scene();
        var lnk = s.Put(s.Desktop, "Word.lnk");
        var seen = new List<UndoEntry>();

        Storage.ConvertItems("g", new[] { new Item { Name = "Word", Target = lnk, Kind = "app" } }, s.Store, new[] { s.Desktop }, MakeLink, new(StringComparer.OrdinalIgnoreCase), seen.Add);

        Assert.Equal(lnk, Assert.Single(seen).From);
    }

    // ───────── I5: 저장소로 옮긴 것도 나중에 되돌린다 ─────────
    [Fact]
    public void UndoEntry_RelinkGroup_FollowsFolderBack()
    {
        var cfg = new Config();
        var g = new Group { Kind = "folder", FolderPath = @"C:\저장\a" };
        cfg.Groups.Add(g);

        Assert.True(UndoLog.RelinkGroup(cfg, new UndoEntry(@"C:\바탕\a", @"C:\저장\a", DateTime.Now) { RelinkGroupId = g.Id }, @"C:\바탕\a (2)"));

        Assert.Equal(@"C:\바탕\a (2)", g.FolderPath);
    }

    [Fact]
    public void UndoEntry_RelinkGroup_GroupGone_ReportsFalse() =>
        Assert.False(UndoLog.RelinkGroup(new Config(), new UndoEntry("a", "b", DateTime.Now) { RelinkGroupId = "없음" }, "c"));

    [Fact]
    public void UndoEntry_RelinkGroupId_SurvivesRestart()
    {
        using var t = new TempDir();
        var file = Path.Combine(t.Path, "undo.json");
        new UndoLog(file).Add(new UndoEntry("a", "b", DateTime.Now) { RelinkGroupId = "g1" });
        Assert.Equal("g1", new UndoLog(file).Entries[0].RelinkGroupId);
    }

    [Fact]
    public void UndoLog_KeepsEnoughForAConversion()
    {
        using var t = new TempDir();
        var log = new UndoLog(Path.Combine(t.Path, "undo.json"));
        for (int i = 0; i < 100; i++) log.Add(new UndoEntry($"a{i}", $"b{i}", DateTime.Now));
        Assert.Equal(100, log.Entries.Count);
    }

    // ───────── I8: 저장소로 쓸 수 없는 폴더 ─────────
    [Fact]
    public void StorageCheck_ProtectedFolder_Refused() =>
        Assert.NotNull(Storage.CheckStorage(@"C:\", true, new Config(), @"C:\앱"));

    [Fact]
    public void StorageCheck_InsideGroupFolder_Refused()
    {
        var cfg = new Config();
        cfg.Groups.Add(new Group { Kind = "folder", FolderPath = @"C:\저장\영화" });
        Assert.NotNull(Storage.CheckStorage(@"C:\저장\영화\안쪽", false, cfg, @"C:\앱"));
        Assert.NotNull(Storage.CheckStorage(@"c:\저장\영화", false, cfg, @"C:\앱"));
    }

    [Fact]
    public void StorageCheck_AppDataFolder_Refused() =>
        Assert.NotNull(Storage.CheckStorage(@"C:\앱\저장", false, new Config(), @"C:\앱"));

    [Fact]
    public void StorageCheck_NormalFolder_Ok()
    {
        var cfg = new Config();
        cfg.Groups.Add(new Group { Kind = "folder", FolderPath = @"C:\저장\영화" });
        Assert.Null(Storage.CheckStorage(@"C:\저장", false, cfg, @"C:\앱"));
        Assert.Null(Storage.CheckStorage(@"C:\저장소2", false, cfg, @"C:\앱"));
    }

    [Theory]
    [InlineData(@"C:\저장\영화", true)]  // 다른 그룹이 안쪽에 있다
    [InlineData(@"C:\저장\문서", false)]
    public void ContainsOthers_OtherGroupInside(string folder, bool expected)
    {
        var cfg = new Config { StoragePath = @"C:\저장" };
        var g = new Group { Kind = "folder", FolderPath = folder };
        cfg.Groups.Add(g);
        cfg.Groups.Add(new Group { Kind = "folder", FolderPath = @"C:\저장\영화\액션" });
        Assert.Equal(expected, GroupOut.ContainsOthers(cfg, g));
    }

    [Fact]
    public void ContainsOthers_StorageInside()
    {
        var cfg = new Config { StoragePath = @"C:\상위\저장" };
        var g = new Group { Kind = "folder", FolderPath = @"C:\상위" };
        Assert.True(GroupOut.ContainsOthers(cfg, g));
    }

    [Fact]
    public void ContainsOthers_NamesThatOnlyLookAlike_No()
    {
        var cfg = new Config { StoragePath = @"C:\저장2" };
        var g = new Group { Kind = "folder", FolderPath = @"C:\저장" };
        cfg.Groups.Add(g);
        Assert.False(GroupOut.ContainsOthers(cfg, g));
    }
}
