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

public class BookmarkDropTests
{
    // FILEGROUPDESCRIPTORW: 항목 수(4바이트) + 항목마다 592바이트, 파일 이름은 항목의 72번째 바이트부터 (앞 필드 합: 4+16+8+8+4+8+8+8+4+4)
    static byte[] Descriptor(string fileName)
    {
        var bytes = new byte[4 + 592];
        BitConverter.GetBytes(1).CopyTo(bytes, 0);
        System.Text.Encoding.Unicode.GetBytes(fileName).CopyTo(bytes, 4 + 72);
        return bytes;
    }

    [Fact]
    public void TitleFromDescriptor_ReadsBookmarkTitle() =>
        Assert.Equal("네이버 메일", SiteIcon.TitleFromDescriptor(Descriptor("네이버 메일.url")));

    [Fact]
    public void TitleFromDescriptor_WithoutUrlExtension() =>
        Assert.Equal("메일", SiteIcon.TitleFromDescriptor(Descriptor("메일")));

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void TitleFromDescriptor_TooShort_Null(int size) => Assert.Null(SiteIcon.TitleFromDescriptor(new byte[size]));

    [Fact]
    public void TitleFromDescriptor_Empty_Null() => Assert.Null(SiteIcon.TitleFromDescriptor(new byte[4 + 592]));

    [Fact]
    public void IconFileName_SameHostSameFile()
    {
        var a = SiteIcon.IconFileName(new Uri("https://www.naver.com/a"));
        Assert.Equal(a, SiteIcon.IconFileName(new Uri("https://www.naver.com/b?x=1")));
        Assert.NotEqual(a, SiteIcon.IconFileName(new Uri("https://youtube.com/")));
        Assert.EndsWith(".png", a);
        Assert.DoesNotContain(":", a);
    }
}

public class UrlFileTests
{
    [Theory]
    [InlineData("[InternetShortcut]\r\nURL=https://a.com/\r\n", "https://a.com/")]
    [InlineData("[InternetShortcut]\nIconIndex=0\nurl=https://b.com/x\n", "https://b.com/x")]
    [InlineData("[{000214A0-0000-0000-C000-000000000046}]\r\nProp3=19,2\r\n[InternetShortcut]\r\nURL=https://c.com/\r\n", "https://c.com/")]
    public void UrlFromShortcut_Reads(string text, string expected) =>
        Assert.Equal(expected, SiteIcon.UrlFromShortcut(text));

    [Theory]
    [InlineData("")]
    [InlineData("[InternetShortcut]\r\nIconIndex=0\r\n")]
    [InlineData("URL=file:///C:/x")]
    public void UrlFromShortcut_NoWebAddress_Null(string text) => Assert.Null(SiteIcon.UrlFromShortcut(text));

    [Fact]
    public void Item_SourceFile_IsNotSaved()
    {
        using var t = new TempDir();
        var p = new Paths(t.Path); p.EnsureDirs();
        var c = new Config();
        c.Groups.Add(new Group { Items = { new Item { Kind = "url", Target = "https://a.com/", SourceFile = @"C:\x\a.url" } } });
        Store.Save(c, p);
        Assert.DoesNotContain("SourceFile", File.ReadAllText(p.ConfigFile));
    }
}

public class PinLinkTests
{
    [Theory]
    [InlineData(@"""C:\Program Files\Google\Chrome\Application\chrome.exe"" --single-argument %1", @"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData(@"C:\x\browser.exe -url %1", @"C:\x\browser.exe")]
    [InlineData("", null)]
    [InlineData("notepad", null)]
    public void ExeFromCommand(string command, string? expected) =>
        Assert.Equal(expected, SiteIcon.ExeFromCommand(command));

    [Fact]
    public void IcoFromPng_WrapsPngInIcoContainer()
    {
        var png = new byte[] { 1, 2, 3, 4, 5 };
        var ico = SiteIcon.IcoFromPng(png, 32, 48);
        Assert.Equal(new byte[] { 0, 0, 1, 0, 1, 0 }, ico[..6]);          // 헤더: 아이콘 1개
        Assert.Equal(32, ico[6]);                                         // 폭
        Assert.Equal(48, ico[7]);                                         // 높이
        Assert.Equal(png.Length, BitConverter.ToInt32(ico, 14));          // 크기
        Assert.Equal(22, BitConverter.ToInt32(ico, 18));                  // 위치
        Assert.Equal(png, ico[22..]);
    }

    [Fact]
    public void IcoFromPng_256IsWrittenAsZero()
    {
        var ico = SiteIcon.IcoFromPng(new byte[] { 9 }, 256, 300);
        Assert.Equal(0, ico[6]);
        Assert.Equal(0, ico[7]);
    }
}
