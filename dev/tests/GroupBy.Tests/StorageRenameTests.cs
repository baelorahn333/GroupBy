using Xunit;

namespace GroupBy.Tests;

/// <summary>저장소로 고를 수 있는 곳, 그룹 이름을 바꿀 때 폴더 이름도 바꾸기.</summary>
[Collection("FolderOps")]
public class StorageRenameTests : IDisposable
{
    static readonly string[] Desktops = { @"C:\Users\나\OneDrive\바탕 화면", @"C:\Users\Public\Desktop" };

    public void Dispose() => FolderOps.DirectoryMove = Directory.Move;

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData(@"C:\Users\나\OneDrive\문서")]
    [InlineData(@"C:\Users\나")]
    [InlineData(@"C:\GroupBy")]
    public void Storage_Allowed(string path) =>
        Assert.Null(Storage.CheckStorage(path, Desktops, new Config(), @"C:\앱"));

    [Theory]
    [InlineData(@"C:\Users\나\OneDrive\바탕 화면")]
    [InlineData(@"c:\users\public\desktop\")]
    [InlineData(@"C:\Users\나\OneDrive\바탕 화면\저장소")] // 바탕화면 안쪽도 바탕화면에 보인다
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Windows\Temp")]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"D:\Program Files (x86)\a")]
    [InlineData(@"C:\ProgramData")]
    [InlineData(@"C:\앱\저장")]
    public void Storage_Refused(string path) =>
        Assert.NotNull(Storage.CheckStorage(path, Desktops, new Config(), @"C:\앱"));

    [Fact]
    public void Storage_InsideGroupFolder_Refused_ButParentAllowed()
    {
        var cfg = new Config();
        cfg.Groups.Add(new Group { Kind = "folder", FolderPath = @"C:\영화" });
        Assert.NotNull(Storage.CheckStorage(@"C:\영화", Desktops, cfg, @"C:\앱"));
        Assert.NotNull(Storage.CheckStorage(@"C:\영화\안쪽", Desktops, cfg, @"C:\앱"));
        Assert.Null(Storage.CheckStorage(@"C:\", Desktops, cfg, @"C:\앱"));
        Assert.Null(Storage.CheckStorage(@"C:\영화2", Desktops, cfg, @"C:\앱"));
    }

    // ───────── 폴더 이름 바꾸기 ─────────
    [Fact]
    public void RenameFolder_KeepsContents()
    {
        using var t = new TempDir();
        var d = Directory.CreateDirectory(Path.Combine(t.Path, "옛이름")).FullName;
        File.WriteAllText(Path.Combine(d, "a.txt"), "내용");

        var r = FolderOps.RenameFolder(d, "새이름");

        Assert.True(r.Ok);
        Assert.Equal(Path.Combine(t.Path, "새이름"), r.Dest);
        Assert.False(Directory.Exists(d));
        Assert.Equal("내용", File.ReadAllText(Path.Combine(r.Dest, "a.txt")));
    }

    [Fact]
    public void RenameFolder_NameTaken_NotMerged()
    {
        using var t = new TempDir();
        var d = Directory.CreateDirectory(Path.Combine(t.Path, "옛이름")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(t.Path, "새이름")).FullName;
        File.WriteAllText(Path.Combine(other, "기존.txt"), "x");

        var r = FolderOps.RenameFolder(d, "새이름");

        Assert.Equal(Path.Combine(t.Path, "새이름 (2)"), r.Dest);
        Assert.Single(Directory.GetFiles(other));
    }

    [Fact]
    public void RenameFolder_SameName_NothingHappens()
    {
        using var t = new TempDir();
        var d = Directory.CreateDirectory(Path.Combine(t.Path, "이름")).FullName;
        var r = FolderOps.RenameFolder(d, "이름");
        Assert.True(r.Ok);
        Assert.Equal(d, r.Dest);
    }

    [Fact]
    public void RenameFolder_OnlyCaseChanges_NoNumber()
    {
        using var t = new TempDir();
        var d = Directory.CreateDirectory(Path.Combine(t.Path, "movie")).FullName;

        var r = FolderOps.RenameFolder(d, "Movie");

        Assert.Equal(Path.Combine(t.Path, "Movie"), r.Dest);
        Assert.Equal("Movie", new DirectoryInfo(t.Path).GetDirectories().Single().Name);
    }

    [Theory]
    [InlineData(@"a/b", "a_b")]
    [InlineData(@"..\밖", ".._밖")]
    public void RenameFolder_UnsafeName_StaysBeside(string name, string expected)
    {
        using var t = new TempDir();
        var d = Directory.CreateDirectory(Path.Combine(t.Path, "옛이름")).FullName;
        Assert.Equal(Path.Combine(t.Path, expected), FolderOps.RenameFolder(d, name).Dest);
    }

    [Fact]
    public void RenameFolder_Fails_ReportsAndKeepsFolder()
    {
        using var t = new TempDir();
        var d = Directory.CreateDirectory(Path.Combine(t.Path, "옛이름")).FullName;
        FolderOps.DirectoryMove = (_, _) => throw new IOException("사용 중", unchecked((int)0x80070020));

        var r = FolderOps.RenameFolder(d, "새이름");

        Assert.False(r.Ok);
        Assert.Equal(FolderOps.ErrInUse, r.Error);
        Assert.True(Directory.Exists(d));
    }

    [Fact]
    public void RenameFolder_Missing_Reports()
    {
        using var t = new TempDir();
        var r = FolderOps.RenameFolder(Path.Combine(t.Path, "없음"), "새이름");
        Assert.False(r.Ok);
        Assert.Equal(FolderOps.ErrMissing, r.Error);
    }

    [Fact]
    public void UndoLog_FollowsRenamedFolder_AndSurvivesRestart()
    {
        using var t = new TempDir();
        var file = Path.Combine(t.Path, "undo.json");
        var log = new UndoLog(file);
        log.Add(new UndoEntry(@"C:\바탕\a.txt", @"C:\옛\a.txt", DateTime.Now));
        log.Add(new UndoEntry(@"C:\옛\b.txt", @"D:\밖\b.txt", DateTime.Now));
        log.Add(new UndoEntry(@"C:\바탕\c.txt", @"C:\옛2\c.txt", DateTime.Now));

        log.RenameFolder(@"C:\옛", @"C:\새");

        var again = new UndoLog(file).Entries;
        Assert.Equal(@"C:\새\a.txt", again.Single(e => e.From == @"C:\바탕\a.txt").To);
        Assert.Contains(again, e => e.From == @"C:\새\b.txt");
        Assert.Equal(@"C:\옛2\c.txt", again.Single(e => e.From == @"C:\바탕\c.txt").To);
    }

    [Fact]
    public void UndoEntry_MovedFolderItself_FollowsToo()
    {
        using var t = new TempDir();
        var log = new UndoLog(Path.Combine(t.Path, "undo.json"));
        log.Add(new UndoEntry(@"C:\바탕\옛", @"C:\옛", DateTime.Now) { RelinkGroupId = "g" });

        log.RenameFolder(@"C:\옛", @"C:\새");

        Assert.Equal(@"C:\새", log.Entries[0].To);
        Assert.Equal("g", log.Entries[0].RelinkGroupId);
    }
}
