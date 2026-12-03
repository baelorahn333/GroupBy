namespace GroupBy.Tests;

public class DragOutTests : IDisposable
{
    readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    [Theory]
    [InlineData("file", @"C:\a\b.docx", DragOutKind.AsIs)]
    [InlineData("folder", @"C:\a\폴더", DragOutKind.AsIs)]
    [InlineData("app", @"C:\a\앱.lnk", DragOutKind.AsIs)]
    [InlineData("app", @"C:\a\tool.exe", DragOutKind.Shortcut)]   // 프로그램 본체는 복사하지 않는다
    [InlineData("app", @"C:\a\run.BAT", DragOutKind.Shortcut)]
    [InlineData("url", "https://a.com/", DragOutKind.UrlFile)]
    public void Classify_ByKind(string kind, string target, DragOutKind expected) =>
        Assert.Equal(expected, DragOut.Classify(new Item { Kind = kind, Target = target }));

    [Fact]
    public void WriteUrlFile_MakesInternetShortcut()
    {
        var p = Exporter.WriteUrlFile(new Item { Name = "메일", Target = "https://m.example.com/", Kind = "url" }, _t.Path);
        Assert.Equal(Path.Combine(_t.Path, "메일.url"), p);
        Assert.Contains("URL=https://m.example.com/", File.ReadAllText(p));
    }

    [Fact]
    public void WriteUrlFile_DoesNotOverwrite()
    {
        var it = new Item { Name = "a/b", Target = "https://a.com/", Kind = "url" };
        Assert.Equal("a_b.url", Path.GetFileName(Exporter.WriteUrlFile(it, _t.Path)));
        Assert.Equal("a_b (2).url", Path.GetFileName(Exporter.WriteUrlFile(it, _t.Path)));
    }
}
