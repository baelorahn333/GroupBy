using System.Diagnostics;
using System.Text;
using Xunit;

namespace GroupBy.Tests;

/// <summary>그룹 안 파일 이름 검색.</summary>
public class FileSearchTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "GroupByTest_" + Guid.NewGuid().ToString("N"));

    public FileSearchTests() => Directory.CreateDirectory(_root);

    string? _link;

    public void Dispose()
    {
        if (_link != null) Directory.Delete(_link); // 연결만 먼저 지운다 (폴더째 지우기는 정션에서 실패한다)
        Directory.Delete(_root, true);
    }

    string Dir(string relative) => Directory.CreateDirectory(Path.Combine(_root, relative)).FullName;

    string Touch(string relative)
    {
        var p = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "");
        return p;
    }

    static Group Folder(string name, string path) => new() { Name = name, Kind = "folder", FolderPath = path };

    [Theory]
    [InlineData("토익 문제 1회.pdf", "토익", true)]
    [InlineData("Report.PDF", "report", true)] // 대소문자 구분 없음
    [InlineData("토익 문제 1회.pdf", "1회 토익", true)] // 띄어 쓴 낱말은 순서와 상관없이 모두 있어야 한다
    [InlineData("토익 문제 1회.pdf", "토익 영어", false)]
    [InlineData("토익.pdf", "한글", false)]
    [InlineData("토익.pdf", "", false)]
    [InlineData("토익.pdf", "   ", false)]
    public void Matches_ByName(string name, string query, bool expected) =>
        Assert.Equal(expected, FileSearch.Matches(name, query));

    [Fact]
    public void Matches_KoreanFromDifferentNormalization() =>
        Assert.True(FileSearch.Matches("토익.pdf".Normalize(NormalizationForm.FormD), "토익")); // 맥 등에서 온 파일 이름

    [Fact]
    public void Find_IncludesSubfoldersAndFolders()
    {
        var a = Dir("a");
        var deep = Touch(@"a\안쪽\더 안쪽\보고서.txt");
        var folder = Dir(@"a\보고서 모음");
        Touch(@"a\다른 파일.txt");

        var hits = FileSearch.Find(new[] { Folder("A", a) }, "보고서").Select(h => h.Path).ToList();

        Assert.Equal(2, hits.Count);
        Assert.Contains(deep, hits);
        Assert.Contains(folder, hits);
    }

    [Fact]
    public void Find_SkipsHiddenAndSystem()
    {
        var a = Dir("a");
        File.SetAttributes(Touch(@"a\찾기 숨김.txt"), FileAttributes.Hidden);
        var hiddenDir = Dir(@"a\숨은 폴더");
        File.SetAttributes(hiddenDir, FileAttributes.Directory | FileAttributes.Hidden);
        Touch(@"a\숨은 폴더\찾기 안쪽.txt");
        var shown = Touch(@"a\찾기 보임.txt");

        var hits = FileSearch.Find(new[] { Folder("A", a) }, "찾기").Select(h => h.Path).ToList();

        Assert.Equal(new[] { shown }, hits);
    }

    [Fact]
    public void Find_ListGroupItems()
    {
        var item = new Item { Name = "네이버 메일", Target = "https://mail.naver.com", Kind = "url" };
        var g = new Group { Name = "사이트", Kind = "list", Items = { item, new Item { Name = "다음" } } };

        var hit = Assert.Single(FileSearch.Find(new[] { g }, "메일"));

        Assert.Same(item, hit.Item);
        Assert.Same(g, hit.Group);
        Assert.Null(hit.Path);
    }

    [Fact]
    public void Find_NestedGroup_BelongsToInnerGroupOnce()
    {
        var outer = Dir("바깥");
        var inner = Dir(@"바깥\안쪽 그룹");
        var f = Touch(@"바깥\안쪽 그룹\찾기.txt");
        var o = Folder("바깥", outer);
        var i = Folder("안쪽", inner);

        var hit = Assert.Single(FileSearch.Find(new[] { o, i }, "찾기"));

        Assert.Equal(f, hit.Path);
        Assert.Same(i, hit.Group);
    }

    [Fact]
    public void Find_SameFolderInTwoGroups_NoDuplicates()
    {
        var a = Dir("a");
        Touch(@"a\찾기.txt");

        Assert.Single(FileSearch.Find(new[] { Folder("1", a), Folder("2", a + "\\") }, "찾기"));
    }

    [Fact]
    public void Find_MissingFolder_IsSkipped()
    {
        var a = Dir("a");
        var f = Touch(@"a\찾기.txt");

        var hit = Assert.Single(FileSearch.Find(new[] { Folder("없음", Path.Combine(_root, "없는 폴더")), Folder("A", a) }, "찾기"));

        Assert.Equal(f, hit.Path);
    }

    [Fact]
    public void Find_GroupWithoutFolderPath_IsSkipped()
    {
        var a = Dir("a");
        var f = Touch(@"a\찾기.txt");

        var hit = Assert.Single(FileSearch.Find(new[] { Folder("빈 경로", ""), Folder("A", a) }, "찾기"));

        Assert.Equal(f, hit.Path);
    }

    [Fact]
    public void Find_StopsAtMaxHits()
    {
        var a = Dir("a");
        for (int i = 0; i < FileSearch.MaxHits + 5; i++) Touch($@"a\찾기 {i}.txt");

        Assert.Equal(FileSearch.MaxHits, FileSearch.Find(new[] { Folder("A", a) }, "찾기").Count());
    }

    [Fact]
    public void Find_Cancelled_StopsWithoutThrowing()
    {
        var a = Dir("a");
        Touch(@"a\찾기.txt");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Empty(FileSearch.Find(new[] { Folder("A", a) }, "찾기", cts.Token));
    }

    [Fact]
    public void Find_DoesNotFollowJunctionLoop()
    {
        var a = Dir("a");
        var f = Touch(@"a\찾기.txt");
        _link = Path.Combine(a, "되돌아가는 연결");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{_link}\" \"{a}\"") { UseShellExecute = false, CreateNoWindow = true })!)
            p.WaitForExit();
        Assert.True(Directory.Exists(_link));

        var hit = Assert.Single(FileSearch.Find(new[] { Folder("A", a) }, "찾기"));

        Assert.Equal(f, hit.Path);
    }

    [Fact]
    public void Where_ShowsGroupAndInnerFolders()
    {
        var g = Folder("토익", @"C:\토익 문제들");

        Assert.Equal("토익", FileSearch.Where(new SearchHit(g, @"C:\토익 문제들\1회.pdf", null)));
        Assert.Equal("토익 › 2024 › 듣기", FileSearch.Where(new SearchHit(g, @"C:\토익 문제들\2024\듣기\1회.pdf", null)));
        Assert.Equal("사이트", FileSearch.Where(new SearchHit(new Group { Name = "사이트" }, null, new Item())));
    }
}
