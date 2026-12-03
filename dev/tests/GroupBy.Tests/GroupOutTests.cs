using Xunit;

namespace GroupBy.Tests;

/// <summary>그룹을 탐색기·바탕화면에 끌어내기: 어떤 선택지를 줄지, 되돌리기, 쓰지 않는 사진 정리.</summary>
public class GroupOutTests
{
    [Theory]
    [InlineData(@"C:\저장소\영화", @"C:\Users\나\바탕 화면", GroupOutChoice.MoveOrCopy)]
    [InlineData(@"C:\저장소\영화", @"D:\백업", GroupOutChoice.MoveOrCopy)]
    [InlineData(@"C:\저장소\영화", @"C:\저장소\문서", GroupOutChoice.MoveOrCopy)]
    [InlineData(@"C:\저장소\영화", @"C:\저장소", GroupOutChoice.CopyOnly)] // 이미 있는 위치
    [InlineData(@"C:\저장소\영화", @"c:\저장소\", GroupOutChoice.CopyOnly)]
    [InlineData(@"C:\저장소\영화", @"C:\저장소\영화", GroupOutChoice.Refuse)] // 자기 자신
    [InlineData(@"C:\저장소\영화", @"C:\저장소\영화\액션", GroupOutChoice.Refuse)] // 자기 안쪽
    [InlineData(@"C:\저장소\영화", @"C:\저장소\영화2", GroupOutChoice.MoveOrCopy)] // 이름만 비슷한 옆 폴더
    public void ChoiceFor(string group, string target, GroupOutChoice expected) =>
        Assert.Equal(expected, GroupOut.ChoiceFor(group, target, isProtected: false));

    [Fact]
    public void ChoiceFor_ProtectedFolder_CopyOnly() =>
        Assert.Equal(GroupOutChoice.CopyOnly, GroupOut.ChoiceFor(@"C:\Users\나\문서", @"D:\백업", isProtected: true));

    [Fact]
    public void ChoiceFor_ProtectedFolder_IntoItself_StillRefused() =>
        Assert.Equal(GroupOutChoice.Refuse, GroupOut.ChoiceFor(@"C:\Users\나\문서", @"C:\Users\나\문서\a", isProtected: true));

    [Fact]
    public void Restore_PutsGroupBackAtItsPlace_WithNewPath()
    {
        var cfg = new Config();
        cfg.Groups.Add(new Group { Name = "a" });
        cfg.Groups.Add(new Group { Name = "c" });
        var g = new Group { Name = "b", Kind = "folder", FolderPath = @"C:\옛", CoverImage = "표지", PreviewGrid = new GridSize(3, 3) };

        GroupOut.Restore(cfg, g, 1, @"C:\저장소\b (2)");

        Assert.Same(g, cfg.Groups[1]);
        Assert.Equal(@"C:\저장소\b (2)", g.FolderPath);
        Assert.Equal("표지", g.CoverImage);
        Assert.Equal(new GridSize(3, 3), g.PreviewGrid);
    }

    [Fact]
    public void Restore_IndexPastEnd_GoesLast()
    {
        var cfg = new Config();
        cfg.Groups.Add(new Group { Name = "a" });
        var g = new Group { Name = "b" };
        GroupOut.Restore(cfg, g, 9, "x");
        Assert.Same(g, cfg.Groups[^1]);
    }

    [Fact]
    public void CleanupCovers_DeletesOnlyUnusedFiles()
    {
        using var t = new TempDir();
        var dir = Directory.CreateDirectory(Path.Combine(t.Path, "covers")).FullName;
        var used = Path.Combine(dir, "사용.png");
        var unused = Path.Combine(dir, "남음.png");
        File.WriteAllText(used, "x");
        File.WriteAllText(unused, "x");
        var cfg = new Config();
        cfg.Groups.Add(new Group { CoverImage = used.ToUpperInvariant() });

        Covers.Cleanup(cfg, dir);

        Assert.True(File.Exists(used));
        Assert.False(File.Exists(unused));
    }

    [Fact]
    public void CleanupCovers_NoFolder_NoError()
    {
        using var t = new TempDir();
        Covers.Cleanup(new Config(), Path.Combine(t.Path, "없음"));
    }
}
