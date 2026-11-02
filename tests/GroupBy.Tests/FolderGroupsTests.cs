namespace GroupBy.Tests;

public class FolderGroupsTests : IDisposable
{
    readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public void FromPaths_Folder_BecomesLinkedFolderGroup()
    {
        var d = _t.Sub("영화");
        var r = FolderGroups.FromPaths(new[] { d }, Array.Empty<Group>());
        var g = Assert.Single(r.Added);
        Assert.Equal("영화", g.Name);
        Assert.Equal("folder", g.Kind);
        Assert.Equal(d, g.FolderPath);
        Assert.Empty(r.AlreadyLinked);
        Assert.True(Directory.Exists(d)); // 폴더는 그대로
    }

    [Fact]
    public void FromPaths_FilesAreIgnored()
    {
        var f = TempDir.Touch(_t.Path, "a.txt");
        var r = FolderGroups.FromPaths(new[] { f }, Array.Empty<Group>());
        Assert.Empty(r.Added);
        Assert.Empty(r.AlreadyLinked);
    }

    [Fact]
    public void FromPaths_SeveralFolders_MakeSeveralGroups()
    {
        var r = FolderGroups.FromPaths(new[] { _t.Sub("a"), _t.Sub("b") }, Array.Empty<Group>());
        Assert.Equal(new[] { "a", "b" }, r.Added.Select(g => g.Name));
    }

    [Fact]
    public void FromPaths_AlreadyLinked_IsNotAddedTwice()
    {
        var d = _t.Sub("영화");
        var existing = new[] { new Group { Name = "내 영화", Kind = "folder", FolderPath = d.ToUpperInvariant() + "\\" } };
        var r = FolderGroups.FromPaths(new[] { d }, existing);
        Assert.Empty(r.Added);
        Assert.Equal(new[] { "내 영화" }, r.AlreadyLinked);
    }

    [Fact]
    public void FromPaths_SameFolderTwice_AddedOnce()
    {
        var d = _t.Sub("영화");
        Assert.Single(FolderGroups.FromPaths(new[] { d, d + "\\" }, Array.Empty<Group>()).Added);
    }

    [Fact]
    public void FromPaths_DriveRoot_UsesPathAsName()
    {
        var root = Path.GetPathRoot(_t.Path)!;
        Assert.Equal(root, Assert.Single(FolderGroups.FromPaths(new[] { root }, Array.Empty<Group>()).Added).Name);
    }

    [Fact]
    public void ContainsFolder_DetectsDirectories()
    {
        Assert.True(FolderGroups.ContainsFolder(new[] { TempDir.Touch(_t.Path, "a.txt"), _t.Sub("d") }));
        Assert.False(FolderGroups.ContainsFolder(new[] { TempDir.Touch(_t.Path, "b.txt") }));
    }
}
