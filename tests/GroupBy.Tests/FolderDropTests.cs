namespace GroupBy.Tests;

public class FolderDropTests : IDisposable
{
    readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    [Theory]
    [InlineData(@"C:\x\movie.mp4", DropAction.Transfer)]
    [InlineData(@"C:\x\보고서.docx", DropAction.Transfer)]
    [InlineData(@"C:\x\tool.exe", DropAction.Shortcut)]   // 프로그램은 옮기면 망가진다
    [InlineData(@"C:\x\setup.MSI", DropAction.Shortcut)]
    [InlineData(@"C:\x\run.bat", DropAction.Shortcut)]
    [InlineData(@"C:\x\앱.lnk", DropAction.CopyAsIs)]     // 바로가기는 복사만
    [InlineData(@"C:\x\사이트.url", DropAction.CopyAsIs)]
    public void Classify_ByKind(string path, DropAction expected) =>
        Assert.Equal(expected, FolderOps.Classify(path, @"C:\영화"));

    [Fact]
    public void Classify_AlreadyInThatFolder_Skips() =>
        Assert.Equal(DropAction.Skip, FolderOps.Classify(@"C:\영화\a.mp4", @"C:\영화\"));

    [Fact]
    public void Classify_TheFolderItself_Skips() =>
        Assert.Equal(DropAction.Skip, FolderOps.Classify(@"C:\영화", @"C:\영화"));

    [Fact]
    public void Classify_DirectoryWithExeLikeName_Transfers()
    {
        var d = _t.Sub("app.exe");
        Assert.Equal(DropAction.Transfer, FolderOps.Classify(d, @"C:\영화"));
    }

    [Fact]
    public void NewGroupFolder_UsesSafeUniqueName()
    {
        var docs = _t.Sub("docs");
        Assert.Equal(Path.Combine(docs, "GroupBy", "영화"), FolderOps.NewGroupFolder(docs, "영화"));
        Assert.Equal(Path.Combine(docs, "GroupBy", "a_b"), FolderOps.NewGroupFolder(docs, "a/b"));
        Directory.CreateDirectory(Path.Combine(docs, "GroupBy", "영화"));
        Assert.Equal(Path.Combine(docs, "GroupBy", "영화 (2)"), FolderOps.NewGroupFolder(docs, "영화"));
    }

    [Theory]
    [InlineData(@"C:\Users\나\OneDrive\바탕 화면\영화", "OneDrive › 바탕 화면 › 영화")]
    [InlineData(@"D:\영화", "D: › 영화")]
    [InlineData(@"D:\", "D:")]
    public void Trail_ShowsLastThreeParts(string path, string expected) =>
        Assert.Equal(expected, FolderOps.Trail(path));
}
