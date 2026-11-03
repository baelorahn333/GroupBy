using Xunit;

namespace GroupBy.Tests;

/// <summary>그룹 순서 바꾸기, 그룹별 아이콘 배열, 그룹 대표 사진, 사진 파일 구분.</summary>
public class GroupLookTests
{
    static List<Group> Three() => new() { new Group { Name = "a" }, new Group { Name = "b" }, new Group { Name = "c" } };
    static string Names(List<Group> l) => string.Concat(l.Select(g => g.Name));

    [Theory]
    [InlineData("a", "c", "bca")] // 뒤로
    [InlineData("c", "a", "cab")] // 앞으로
    [InlineData("a", "b", "bac")]
    public void MoveGroup_TakesTargetPlace(string from, string to, string expected)
    {
        var l = Three();
        Assert.True(GroupOrder.Move(l, l.First(g => g.Name == from).Id, l.First(g => g.Name == to).Id));
        Assert.Equal(expected, Names(l));
    }

    [Fact]
    public void MoveGroup_ToEnd_WhenNoTarget()
    {
        var l = Three();
        Assert.True(GroupOrder.Move(l, l[0].Id, null));
        Assert.Equal("bca", Names(l));
    }

    [Fact]
    public void MoveGroup_OntoItself_NothingChanges()
    {
        var l = Three();
        Assert.False(GroupOrder.Move(l, l[1].Id, l[1].Id));
        Assert.Equal("abc", Names(l));
    }

    [Fact]
    public void MoveGroup_UnknownGroup_NothingChanges()
    {
        var l = Three();
        Assert.False(GroupOrder.Move(l, "없음", l[0].Id));
        Assert.Equal("abc", Names(l));
    }

    // ───────── 그룹별 아이콘 배열 ─────────
    [Fact]
    public void PreviewOf_FollowsConfig_UntilGroupHasItsOwn()
    {
        var cfg = new Config { PreviewGrid = new GridSize(3, 3) };
        var g = new Group();
        Assert.Equal(new GridSize(3, 3), cfg.PreviewOf(g));
        g.PreviewGrid = new GridSize(4, 2);
        Assert.Equal(new GridSize(4, 2), cfg.PreviewOf(g));
    }

    [Fact]
    public void GroupPreview_And_Cover_SurviveSaveAndLoad()
    {
        using var t = new TempDir();
        var p = new Paths(t.Path);
        p.EnsureDirs();
        var cfg = new Config();
        cfg.Groups.Add(new Group { PreviewGrid = new GridSize(4, 2), CoverImage = @"C:\표지.png" });

        Store.Save(cfg, p);
        var g = Store.Load(p, out _).Groups[0];

        Assert.Equal(new GridSize(4, 2), g.PreviewGrid);
        Assert.Equal(@"C:\표지.png", g.CoverImage);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(-1, 2)]
    [InlineData(99, 2)]
    [InlineData(2, 99)]
    [InlineData(0, 1)] // 가로 한 줄은 그룹 칸 안에서 쓰지 않는다
    public void GroupPreview_Invalid_FallsBackToConfig(int c, int r)
    {
        using var t = new TempDir();
        var p = new Paths(t.Path);
        p.EnsureDirs();
        File.WriteAllText(p.ConfigFile, "{\"Groups\":[{\"Name\":\"a\",\"PreviewGrid\":{\"Columns\":" + c + ",\"Rows\":" + r + "}}]}");
        Assert.Null(Store.Load(p, out _).Groups[0].PreviewGrid);
    }

    // ───────── 대표 사진 ─────────
    [Fact]
    public void InstallCover_CopiesFile_OriginalKept()
    {
        using var t = new TempDir();
        var src = Path.Combine(t.Path, "내 사진.png");
        File.WriteAllText(src, "그림");
        var dir = Path.Combine(t.Path, "covers");

        var cover = Covers.Install(src, dir, "그룹1");

        Assert.StartsWith(dir, cover);
        Assert.EndsWith(".png", cover);
        Assert.Equal("그림", File.ReadAllText(cover));
        Assert.True(File.Exists(src));
    }

    [Fact]
    public void InstallCover_SameGroupAgain_NewFileNoOverwrite()
    {
        using var t = new TempDir();
        var src = Path.Combine(t.Path, "a.png");
        File.WriteAllText(src, "1");
        var dir = Path.Combine(t.Path, "covers");
        var first = Covers.Install(src, dir, "g");
        File.WriteAllText(src, "2");

        var second = Covers.Install(src, dir, "g");

        Assert.NotEqual(first, second);
        Assert.Equal("1", File.ReadAllText(first));
    }

    [Fact]
    public void RemoveCover_OnlyInsideCoversFolder()
    {
        using var t = new TempDir();
        var dir = Directory.CreateDirectory(Path.Combine(t.Path, "covers")).FullName;
        var mine = Path.Combine(dir, "g.png");
        var users = Path.Combine(t.Path, "사진.png");
        File.WriteAllText(mine, "x");
        File.WriteAllText(users, "x");

        Covers.Remove(mine, dir);
        Covers.Remove(users, dir);
        Covers.Remove(null, dir);

        Assert.False(File.Exists(mine));
        Assert.True(File.Exists(users));
    }

    [Theory]
    [InlineData("a.jpg", true)]
    [InlineData("a.JPEG", true)]
    [InlineData("a.png", true)]
    [InlineData("a.gif", true)]
    [InlineData("a.bmp", true)]
    [InlineData("a.webp", true)]
    [InlineData("a.heic", true)]
    [InlineData("a.tiff", true)]
    [InlineData("a.docx", false)]
    [InlineData("a.mp4", false)]
    [InlineData("a.lnk", false)]
    [InlineData("a", false)]
    public void IsImage(string name, bool expected) => Assert.Equal(expected, Covers.IsImage(name));
}

/// <summary>움직이는 GIF 커버와 그룹 안 새 폴더.</summary>
public class CoverGifAndFolderTests
{
    [Theory]
    [InlineData("a.gif", true)]
    [InlineData("a.GIF", true)]
    [InlineData("a.png", false)]
    public void IsGif(string name, bool expected) => Assert.Equal(expected, Covers.IsGif(name));

    [Theory]
    [InlineData(5, 50)]
    [InlineData(10, 100)]
    [InlineData(2, 20)]
    [InlineData(1, 100)] // 너무 짧은 값은 브라우저처럼 0.1초로 본다
    [InlineData(0, 100)]
    public void GifDelay_InMilliseconds(int hundredths, int expected) =>
        Assert.Equal(expected, Covers.GifDelayMs(hundredths));

    [Fact]
    public void NewSubfolder_CreatedInsideGroup()
    {
        using var t = new TempDir();
        var path = FolderOps.NewSubfolder(t.Path, "자료");
        Assert.Equal(Path.Combine(t.Path, "자료"), path);
        Assert.True(Directory.Exists(path));
    }

    [Fact]
    public void NewSubfolder_SameName_NotMerged()
    {
        using var t = new TempDir();
        var first = FolderOps.NewSubfolder(t.Path, "자료");
        File.WriteAllText(Path.Combine(first, "기존.txt"), "x");

        Assert.Equal(Path.Combine(t.Path, "자료 (2)"), FolderOps.NewSubfolder(t.Path, "자료"));
        Assert.True(File.Exists(Path.Combine(first, "기존.txt")));
    }

    [Fact]
    public void NewSubfolder_UnsafeName_StaysInside()
    {
        using var t = new TempDir();
        var path = FolderOps.NewSubfolder(t.Path, @"..\밖");
        Assert.StartsWith(t.Path, path);
        Assert.Equal(t.Path, Path.GetDirectoryName(path));
    }
}
