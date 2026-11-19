using System.Text.Json;

namespace GroupBy.Tests;

public class InnerFolderTests
{
    static Group Root(string path) => new()
    {
        Name = "사진", Kind = "folder", FolderPath = path, OwnedFolder = path,
        MoveWithoutAsking = true, ItemOrder = new() { "b.txt", "a.txt" },
    };

    [Fact]
    public void Inner_points_at_the_folder_and_remembers_one_level_up()
    {
        var root = Root(@"C:\저장소\사진");
        var trip = root.Inner(@"C:\저장소\사진\여행");
        var jeju = trip.Inner(@"C:\저장소\사진\여행\제주");

        Assert.Equal("제주", jeju.Name);
        Assert.Equal(@"C:\저장소\사진\여행\제주", jeju.FolderPath);
        Assert.True(jeju.IsFolder);
        Assert.True(jeju.IsInner);
        Assert.Same(trip, jeju.Parent);
        Assert.Same(root, jeju.Root);
        Assert.False(root.IsInner);
        Assert.Same(root, root.Root);
    }

    [Fact]
    public void Inner_does_not_inherit_icon_order_or_ownership()
    {
        var inner = Root(@"C:\저장소\사진").Inner(@"C:\저장소\사진\여행");

        Assert.Null(inner.ItemOrder);
        Assert.Null(inner.OwnedFolder);
        Assert.False(inner.MoveWithoutAsking); // 그룹의 설정은 Root에서 읽는다
    }

    [Fact]
    public void Inner_of_a_drive_stays_a_drive()
    {
        var drive = ExternalDrives.GroupFor(new ExternalDrive("vol-1", @"E:\", "USB"));
        var inner = drive.Inner(@"E:\문서").Inner(@"E:\문서\2026");

        Assert.True(inner.IsDrive);
        Assert.Equal("vol-1", inner.DriveId);
        Assert.Same(drive, inner.Root);
    }

    [Fact]
    public void Inner_shows_folders_by_name_even_if_a_file_matches_the_group_order()
    {
        using var t = new TempDir();
        var sub = t.Sub("안쪽");
        TempDir.Touch(sub, "a.txt");
        TempDir.Touch(sub, "b.txt");
        var inner = Root(t.Path).Inner(sub);

        var sorted = ItemOrder.Sort(FolderOps.List(inner.FolderPath), inner.ItemOrder);

        Assert.Equal(new[] { "a.txt", "b.txt" }, sorted.Select(p => Path.GetFileName(p)));
    }

    [Fact]
    public void Inner_state_is_not_saved_with_the_group()
    {
        var root = Root(@"C:\저장소\사진");
        var inner = root.Inner(@"C:\저장소\사진\여행");

        var json = JsonSerializer.Serialize(inner); // 위 단계를 저장하면 그룹 전체가 함께 적힌다

        Assert.DoesNotContain("Parent", json);
        Assert.DoesNotContain("Root", json);
    }

    [Fact]
    public void InnerAt_links_every_folder_in_between()
    {
        var root = Root(@"C:\저장소\사진");

        var jeju = root.InnerAt(@"C:\저장소\사진\2026 여행\제주")!;

        Assert.Equal(@"C:\저장소\사진\2026 여행\제주", jeju.FolderPath);
        Assert.Equal(@"C:\저장소\사진\2026 여행", jeju.Parent!.FolderPath);
        Assert.Same(root, jeju.Parent.Parent);
        Assert.Same(root, root.InnerAt(@"C:\저장소\사진\"));
    }

    [Theory]
    [InlineData(@"C:\저장소\사진2\여행")]
    [InlineData(@"C:\저장소")]
    [InlineData(@"D:\사진\여행")]
    public void InnerAt_refuses_folders_outside_the_group(string path)
    {
        Assert.Null(Root(@"C:\저장소\사진").InnerAt(path));
    }

    [Fact]
    public void CanRead_tells_a_missing_folder_from_an_empty_one()
    {
        using var t = new TempDir();

        Assert.True(FolderOps.CanRead(t.Sub("빈 폴더")));
        Assert.False(FolderOps.CanRead(Path.Combine(t.Path, "없는 폴더")));
    }

    [Fact]
    public void Dropping_a_file_from_the_inner_folder_onto_itself_does_nothing()
    {
        using var t = new TempDir();
        var sub = t.Sub("안쪽");
        var file = TempDir.Touch(sub, "a.txt");

        Assert.Equal(DropAction.Skip, FolderOps.Classify(file, Root(t.Path).Inner(sub).FolderPath));
    }
}
