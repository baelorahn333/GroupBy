namespace GroupBy.Tests;

/// <summary>끌어서 순서 바꾸기(세로 막대 자리)와 우클릭 "폴더로 이동"의 폴더 목록.</summary>
public class DropIntoFolderTests
{
    static List<string> L(params string[] names) => names.Select(n => @"C:\g\" + n).ToList();
    static string[] Names(List<string> paths) => paths.Select(p => Path.GetFileName(p)).ToArray();

    [Fact]
    public void MoveNear_PutsBeforeOrAfterTheTarget()
    {
        var before = L("a", "b", "c", "d");
        Assert.True(ItemOrder.MoveNear(before, @"C:\g\a", @"C:\g\c", after: false));
        Assert.Equal(new[] { "b", "a", "c", "d" }, Names(before));

        var after = L("a", "b", "c", "d");
        Assert.True(ItemOrder.MoveNear(after, @"C:\g\a", @"C:\g\c", after: true));
        Assert.Equal(new[] { "b", "c", "a", "d" }, Names(after));

        var back = L("a", "b", "c", "d");
        Assert.True(ItemOrder.MoveNear(back, @"C:\g\d", @"C:\g\a", after: false));
        Assert.Equal(new[] { "d", "a", "b", "c" }, Names(back));
    }

    [Fact]
    public void MoveNear_SameSpot_IsNotAChange()
    {
        var list = L("a", "b", "c");
        Assert.False(ItemOrder.MoveNear(list, @"C:\g\a", @"C:\g\b", after: false)); // a는 이미 b 앞
        Assert.False(ItemOrder.MoveNear(list, @"C:\g\b", @"C:\g\a", after: true));
        Assert.False(ItemOrder.MoveNear(list, @"C:\g\b", @"C:\g\b", after: true));
        Assert.False(ItemOrder.MoveNear(list, @"C:\g\x", @"C:\g\b", after: true));
        Assert.Equal(new[] { "a", "b", "c" }, Names(list));
    }

    [Fact]
    public void MoveTargets_ListsGroupFolders_ShallowFirst_WithoutWhereItAlreadyIs()
    {
        using var t = new TempDir();
        var root = t.Sub("그룹");
        Directory.CreateDirectory(Path.Combine(root, "여행", "제주"));
        Directory.CreateDirectory(Path.Combine(root, "업무"));
        var file = TempDir.Touch(root, "메모.txt");

        var targets = FolderTree.MoveTargets(root, file);

        Assert.Equal(new[] { "업무", "여행", @"여행\제주" }, targets.Select(d => Path.GetRelativePath(root, d)));
    }

    [Fact]
    public void MoveTargets_ForAnInnerFile_IncludesTheGroupTop()
    {
        using var t = new TempDir();
        var root = t.Sub("그룹");
        var jeju = Directory.CreateDirectory(Path.Combine(root, "여행", "제주")).FullName;
        var file = TempDir.Touch(jeju, "바다.png");

        var targets = FolderTree.MoveTargets(root, file);

        Assert.Equal(new[] { ".", "여행" }, targets.Select(d => Path.GetRelativePath(root, d)));
    }

    [Fact]
    public void MoveTargets_ForAFolder_LeavesOutItselfAndItsInside()
    {
        using var t = new TempDir();
        var root = t.Sub("그룹");
        var trip = Directory.CreateDirectory(Path.Combine(root, "여행")).FullName;
        Directory.CreateDirectory(Path.Combine(trip, "제주"));
        Directory.CreateDirectory(Path.Combine(root, "여행 2"));

        var targets = FolderTree.MoveTargets(root, trip);

        Assert.Equal(new[] { "여행 2" }, targets.Select(d => Path.GetRelativePath(root, d)));
    }

    [Fact]
    public void MoveTargets_StopsAtTheLimit()
    {
        using var t = new TempDir();
        var root = t.Sub("그룹");
        for (int i = 0; i < 40; i++) Directory.CreateDirectory(Path.Combine(root, $"폴더 {i:00}"));

        Assert.Equal(FolderTree.MaxTargets, FolderTree.MoveTargets(root, Path.Combine(root, "x.txt")).Count);
    }

    [Fact]
    public void HoldsGroups_FindsGroupFoldersAndStorageInside()
    {
        var cfg = new Config { StoragePath = @"C:\저장소" };
        cfg.Groups.Add(new Group { Kind = "folder", FolderPath = @"C:\일\보관" });

        Assert.True(GroupOut.HoldsGroups(cfg, @"C:\일"));       // 안에 다른 그룹
        Assert.True(GroupOut.HoldsGroups(cfg, @"C:\일\보관"));  // 그룹 폴더 자체
        Assert.True(GroupOut.HoldsGroups(cfg, @"C:\"));         // 저장소를 품음
        Assert.False(GroupOut.HoldsGroups(cfg, @"C:\일\메모"));
        Assert.False(GroupOut.HoldsGroups(cfg, @"C:\일\보관 2"));
    }

    [Fact]
    public void Label_ShowsGroupTopAndInnerPath()
    {
        Assert.Equal("사진 (맨 위)", FolderTree.Label(@"C:\사진", @"C:\사진", "사진"));
        Assert.Equal("여행 › 제주", FolderTree.Label(@"C:\사진", @"C:\사진\여행\제주", "사진"));
    }
}
