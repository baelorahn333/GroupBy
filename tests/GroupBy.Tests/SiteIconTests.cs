namespace GroupBy.Tests;

public class SiteIconTests
{
    [Fact]
    public void FindIconHref_PrefersAppleTouch_AndResolvesRelative()
    {
        var html = """<link rel="icon" href="/f.ico"><link rel="apple-touch-icon" href="t.png">""";
        Assert.Equal("https://a.com/p/t.png", SiteIcon.FindIconHref(html, new Uri("https://a.com/p/"))!.ToString());
    }

    [Fact]
    public void FindIconHref_PicksLargestSize()
    {
        var html = """<link rel="icon" sizes="16x16" href="/s.png"><link href="/b.png" sizes="192x192" rel="shortcut icon">""";
        Assert.Equal("https://a.com/b.png", SiteIcon.FindIconHref(html, new Uri("https://a.com"))!.ToString());
    }

    [Fact]
    public void FindIconHref_SingleQuotesAndUppercase()
    {
        var html = "<LINK REL='Icon' HREF='//cdn.a.com/i.ico'>";
        Assert.Equal("https://cdn.a.com/i.ico", SiteIcon.FindIconHref(html, new Uri("https://a.com"))!.ToString());
    }

    [Fact]
    public void FindIconHref_None_ReturnsNull() => Assert.Null(SiteIcon.FindIconHref("<html><link rel=\"stylesheet\" href=\"a.css\"></html>", new Uri("https://a.com")));

    [Fact]
    public void FallbackIcon_IsRootFavicon() =>
        Assert.Equal("https://a.com/favicon.ico", SiteIcon.FallbackIcon(new Uri("https://a.com/x/y?z=1")).ToString());

    [Theory]
    [InlineData("naver.com", "https://naver.com/")]
    [InlineData("http://a.com/x", "http://a.com/x")]
    [InlineData("  https://a.com  ", "https://a.com/")]
    public void TryNormalizeUrl_Valid(string i, string o)
    {
        Assert.True(SiteIcon.TryNormalizeUrl(i, out var u));
        Assert.Equal(o, u.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("file:///C:/x")]
    [InlineData("javascript:alert(1)")]
    [InlineData("hello world")]
    public void TryNormalizeUrl_Invalid(string i) => Assert.False(SiteIcon.TryNormalizeUrl(i, out _));

    [Fact]
    public void LetterIcon_IsStable()
    {
        Assert.Equal(SiteIcon.LetterIcon("메일"), SiteIcon.LetterIcon("메일"));
        Assert.Equal("메", SiteIcon.LetterIcon("메일").Letter);
        Assert.Equal("N", SiteIcon.LetterIcon("naver").Letter);
        Assert.Equal("?", SiteIcon.LetterIcon("").Letter);
    }

    [Fact]
    public void AppArgs_OnlyChromium()
    {
        Assert.Equal("--app=https://a.com/", SiteIcon.AppArgs(@"C:\x\chrome.exe", "https://a.com/"));
        Assert.Equal("--app=https://a.com/", SiteIcon.AppArgs(@"C:\x\MSEDGE.EXE", "https://a.com/"));
        Assert.Null(SiteIcon.AppArgs(@"C:\x\firefox.exe", "https://a.com/"));
    }
}

public class IpcTests
{
    [Fact]
    public void RoundTrip()
    {
        Assert.True(Ipc.TryParse(Ipc.FormatToggle(-5, 1080), out var x, out var y));
        Assert.Equal((-5, 1080), (x, y));
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("toggle 1")]
    [InlineData("toggle a b")]
    [InlineData(null)]
    public void Garbage_False(string? s) => Assert.False(Ipc.TryParse(s, out _, out _));
}
