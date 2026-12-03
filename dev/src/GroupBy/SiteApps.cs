using System.IO;
using System.Net.Http;
using System.Windows.Media.Imaging;

namespace GroupBy;

/// <summary>사이트 아이콘 받기. 페이지가 알려 주는 아이콘을 먼저, 없으면 /favicon.ico를 쓴다.</summary>
static class SiteApps
{
    static readonly HttpClient Http = CreateHttp();
    static readonly Dictionary<string, Task<string>> Running = new(); // 같은 사이트를 두 번 받지 않는다

    static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) GroupBy/0.1");
        return c;
    }

    /// <summary>사이트 아이콘을 받아 저장하고 파일 경로를 돌려준다. 못 받으면 null (글자 아이콘을 그대로 쓴다).</summary>
    public static Task<string> FetchIconAsync(Uri page)
    {
        var key = page.Host.ToLowerInvariant();
        lock (Running)
        {
            if (!Running.TryGetValue(key, out var t)) Running[key] = t = Task.Run(() => Fetch(page));
            return t;
        }
    }

    static async Task<string> Fetch(Uri page)
    {
        var file = Path.Combine(App.P.IconsDir, SiteIcon.IconFileName(page));
        if (File.Exists(file)) return file;

        Uri found = null;
        try { found = SiteIcon.FindIconHref(await Http.GetStringAsync(page), page); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { App.Log($"사이트 읽기 실패 {page.Host}: {e.Message}"); }

        if (found != null && await TrySave(found, file)) return file;
        var fallback = SiteIcon.FallbackIcon(page);
        if (found != fallback && await TrySave(fallback, file)) return file;
        return null;
    }

    /// <summary>그림을 받아 가장 큰 크기를 PNG로 저장한다. 그림이 아니면(SVG 등) false.</summary>
    static async Task<bool> TrySave(Uri icon, string file)
    {
        try
        {
            var bytes = await Http.GetByteArrayAsync(icon);
            using var ms = new MemoryStream(bytes);
            var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var biggest = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(biggest));
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using var o = File.Create(file);
            png.Save(o);
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or NotSupportedException or FileFormatException or IOException or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }
}
