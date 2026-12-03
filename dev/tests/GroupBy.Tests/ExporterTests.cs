using System.IO.Compression;

namespace GroupBy.Tests;

public class ExporterTests : IDisposable
{
    readonly TempDir _t = new();
    readonly string Src, Out;

    public ExporterTests() { Src = _t.Sub("src"); Out = _t.Sub("out"); }
    public void Dispose() => _t.Dispose();

    Item F(string rel) => new() { Name = Path.GetFileNameWithoutExtension(rel), Target = TempDir.Touch(Src, rel), Kind = "file" };
    static Group G(string name, params Item[] items) => new() { Name = name, Items = items.ToList() };

    [Fact]
    public void ToFolder_CopiesFilesAndWritesUrlFiles()
    {
        var g = G("업무", F("a.txt"), new Item { Name = "메일", Target = "https://m.example.com", Kind = "url" });
        var r = Exporter.ToFolder(g, Out);
        Assert.Equal(Path.Combine(Out, "업무"), r.Output);
        Assert.True(File.Exists(Path.Combine(r.Output, "a.txt")));
        Assert.Contains("URL=https://m.example.com", File.ReadAllText(Path.Combine(r.Output, "메일.url")));
        Assert.Empty(r.Failed);
        Assert.True(File.Exists(g.Items[0].Target)); // 원본은 그대로
    }

    [Fact]
    public void ToFolder_SameFileNames_BothKept()
    {
        var r = Exporter.ToFolder(G("g", F(@"x\보고서.docx"), F(@"y\보고서.docx")), Out);
        Assert.True(File.Exists(Path.Combine(r.Output, "보고서.docx")));
        Assert.True(File.Exists(Path.Combine(r.Output, "보고서 (2).docx")));
    }

    [Fact]
    public void ToFolder_CopiesFolderItems()
    {
        TempDir.Touch(Src, @"자료\1.txt");
        var g = G("g", new Item { Name = "자료", Target = Path.Combine(Src, "자료"), Kind = "folder" });
        var r = Exporter.ToFolder(g, Out);
        Assert.True(File.Exists(Path.Combine(r.Output, "자료", "1.txt")));
    }

    [Fact]
    public void ToFolder_MissingSource_Reported()
    {
        var r = Exporter.ToFolder(G("g", new Item { Name = "없음", Target = @"C:\nope\x.txt", Kind = "file" }), Out);
        Assert.Single(r.Failed);
        Assert.Equal("원본을 찾을 수 없습니다.", r.Failed[0].Reason);
    }

    [Fact]
    public void ToFolder_AppExe_SkippedWithReason()
    {
        var exe = TempDir.Touch(Src, "tool.exe");
        var r = Exporter.ToFolder(G("g", new Item { Name = "tool", Target = exe, Kind = "app" }), Out);
        Assert.Equal("프로그램은 내보낼 수 없습니다.", Assert.Single(r.Failed).Reason);
    }

    [Fact]
    public void ToFolder_InvalidNameChars_Replaced()
    {
        var r = Exporter.ToFolder(G("a/b:c", new Item { Name = "x?y", Target = "https://a.com", Kind = "url" }), Out);
        Assert.Equal(Path.Combine(Out, "a_b_c"), r.Output);
        Assert.True(File.Exists(Path.Combine(r.Output, "x_y.url")));
    }

    [Fact]
    public void ToFolder_ExistingOutput_GetsNumberedFolder()
    {
        Directory.CreateDirectory(Path.Combine(Out, "g"));
        Assert.EndsWith("g (2)", Exporter.ToFolder(G("g", F("a.txt")), Out).Output);
    }

    [Fact]
    public void ToZip_SameFileNames_BothKept()
    {
        var z = Path.Combine(Out, "g.zip");
        var r = Exporter.ToZip(G("g", F(@"x\보고서.docx"), F(@"y\보고서.docx")), z);
        Assert.Equal(z, r.Output);
        using var a = ZipFile.OpenRead(z);
        Assert.Equal(new[] { "보고서 (2).docx", "보고서.docx" }, a.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void ToZip_ExistingZip_NotOverwritten()
    {
        var z = TempDir.Touch(Out, "g.zip", "old");
        var r = Exporter.ToZip(G("g", F("a.txt")), z);
        Assert.Equal(Path.Combine(Out, "g (2).zip"), r.Output);
        Assert.Equal("old", File.ReadAllText(z));
    }
}
