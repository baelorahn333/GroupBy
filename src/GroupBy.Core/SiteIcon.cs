using System.Globalization;
using System.Text.RegularExpressions;

namespace GroupBy;

/// <summary>사이트 앱: 주소 정리, 사이트 아이콘 찾기, 글자 아이콘, 앱 창 실행 인수.</summary>
public static partial class SiteIcon
{
    static readonly string[] Palette = { "#2563EB", "#15803D", "#CA8A04", "#EA580C", "#7C3AED", "#DB2777", "#0891B2", "#475569" };

    [GeneratedRegex(@"<link\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LinkTag();

    [GeneratedRegex(@"([\w-]+)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))")]
    private static partial Regex Attr();

    /// <summary>페이지 HTML에서 아이콘 주소를 찾는다. apple-touch-icon 우선, 그다음 큰 크기.</summary>
    public static Uri? FindIconHref(string html, Uri page)
    {
        Uri? best = null;
        int bestScore = -1;
        foreach (Match tag in LinkTag().Matches(html))
        {
            var attrs = Attr().Matches(tag.Value).ToDictionary(
                m => m.Groups[1].Value.ToLowerInvariant(),
                m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value,
                StringComparer.Ordinal);
            if (!attrs.TryGetValue("rel", out var rel) || !rel.Contains("icon", StringComparison.OrdinalIgnoreCase)) continue;
            if (!attrs.TryGetValue("href", out var href) || string.IsNullOrWhiteSpace(href)) continue;
            if (!Uri.TryCreate(page, href.Trim(), out var uri)) continue;

            int score = (rel.Contains("apple-touch-icon", StringComparison.OrdinalIgnoreCase) ? 1_000_000 : 0)
                        + Size(attrs.GetValueOrDefault("sizes"));
            if (score > bestScore) { best = uri; bestScore = score; }
        }
        return best;
    }

    public static Uri FallbackIcon(Uri page) => new($"{page.Scheme}://{page.Authority}/favicon.ico");

    /// <summary>레지스트리의 브라우저 실행 명령에서 exe 경로만 꺼낸다. 없으면 null.</summary>
    public static string? ExeFromCommand(string command)
    {
        var c = (command ?? "").Trim();
        if (c.StartsWith('"'))
        {
            var end = c.IndexOf('"', 1);
            return end > 1 ? c[1..end] : null;
        }
        var i = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return i > 0 ? c[..(i + 4)] : null;
    }

    /// <summary>PNG를 바로 가기 아이콘으로 쓸 수 있는 ICO 파일 내용으로 감싼다 (윈도우 비스타 이후 지원 형식).</summary>
    public static byte[] IcoFromPng(byte[] png, int width, int height)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((short)0); w.Write((short)1); w.Write((short)1);  // 헤더: 아이콘 1개
        w.Write((byte)(width >= 256 ? 0 : width));
        w.Write((byte)(height >= 256 ? 0 : height));
        w.Write((byte)0); w.Write((byte)0);                       // 색상 수, 예약
        w.Write((short)1); w.Write((short)32);                    // 평면, 비트
        w.Write(png.Length);
        w.Write(22);                                              // 그림 위치 (헤더 6 + 항목 16)
        w.Write(png);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>.url 파일 내용에서 웹 주소를 읽는다. 없으면 null.</summary>
    public static string? UrlFromShortcut(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var l = line.Trim();
            if (!l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) continue;
            var url = l[4..].Trim();
            return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url : null;
        }
        return null;
    }

    /// <summary>사이트 아이콘을 저장할 파일 이름. 같은 사이트면 같은 파일이다.</summary>
    public static string IconFileName(Uri page)
    {
        var bytes = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(page.Host.ToLowerInvariant()));
        return Convert.ToHexString(bytes)[..16] + ".png";
    }

    /// <summary>크롬 북마크를 끌 때 함께 오는 FILEGROUPDESCRIPTORW에서 제목을 읽는다. 없으면 null.</summary>
    public static string? TitleFromDescriptor(byte[] data)
    {
        const int nameOffset = 4 + 72, descriptorEnd = 4 + 592; // 항목 수 + FILEDESCRIPTORW
        if (data.Length < descriptorEnd) return null;
        var name = System.Text.Encoding.Unicode.GetString(data, nameOffset, descriptorEnd - nameOffset);
        var end = name.IndexOf('\0');
        if (end >= 0) name = name[..end];
        if (name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name.Length == 0 ? null : name;
    }

    /// <summary>첫 글자(대문자)와 이름마다 고정된 색.</summary>
    public static (string Letter, string Color) LetterIcon(string name)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0) return ("?", Palette[0]);
        var letter = StringInfo.GetNextTextElementLength(n) is var len and > 0 ? n[..len].ToUpperInvariant() : "?";
        int sum = 0;
        foreach (var c in n) sum += c;
        return (letter, Palette[sum % Palette.Length]);
    }

    /// <summary>크롬·엣지면 앱 창으로 여는 인수, 아니면 null.</summary>
    public static string? AppArgs(string browserExe, string url)
    {
        var exe = Path.GetFileName(browserExe).ToLowerInvariant();
        return exe is "chrome.exe" or "msedge.exe" ? "--app=" + url : null;
    }

    /// <summary>"naver.com" → https://naver.com/. http/https만 허용.</summary>
    public static bool TryNormalizeUrl(string input, out Uri uri)
    {
        uri = null!;
        var s = (input ?? "").Trim();
        if (s.Length == 0 || s.Any(char.IsWhiteSpace)) return false;
        if (!s.Contains("://", StringComparison.Ordinal) && !s.Contains(':')) s = "https://" + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u)) return false;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return false;
        if (string.IsNullOrEmpty(u.Host)) return false;
        uri = u;
        return true;
    }

    static int Size(string? sizes)
    {
        if (string.IsNullOrWhiteSpace(sizes)) return 0;
        if (sizes.Contains("any", StringComparison.OrdinalIgnoreCase)) return 512;
        var first = sizes.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        var w = first.Split('x', 'X')[0];
        return int.TryParse(w, out var n) ? n : 0;
    }
}
