using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace GroupBy;

/// <summary>움직이는 GIF 커버: 장면들을 칸 크기로 줄여 만들어 두고 차례로 보여 준다.</summary>
static class GifCover
{
    const int MaxPixels = 200, MaxFrames = 120; // 메모리를 적게 쓰려고 크기와 장면 수를 제한한다

    static readonly Dictionary<string, ObjectAnimationUsingKeyFrames> Built = new(); // 화면을 다시 그려도 다시 만들지 않는다
    static readonly Dictionary<string, ImageBrush> Waiting = new();                  // 만드는 중인 GIF와 재생할 브러시
    static int _generation;

    /// <summary>패널을 닫을 때 장면들을 메모리에서 내린다. 만드는 중이던 결과는 버린다.</summary>
    public static void Clear()
    {
        _generation++;
        Built.Clear();
        Waiting.Clear();
    }

    /// <summary>장면이 준비되면 브러시에서 재생한다. 장면이 하나면 그대로 둔다.</summary>
    public static void Play(string path, ImageBrush brush)
    {
        if (Built.TryGetValue(path, out var ready))
        {
            if (ready != null) brush.BeginAnimation(ImageBrush.ImageSourceProperty, ready);
            return;
        }
        bool running = Waiting.ContainsKey(path);
        Waiting[path] = brush;
        if (running) return;

        var dispatcher = brush.Dispatcher;
        int generation = _generation;
        var thread = new Thread(() =>
        {
            ObjectAnimationUsingKeyFrames anim = null;
            try { anim = Build(path); }
            catch (Exception e) { App.Log("GIF 커버를 만들 수 없습니다: " + e.Message); } // 이 스레드의 오류는 프로그램을 끝내므로 모두 받는다
            finally
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (generation != _generation) return;
                    Built[path] = anim;
                    if (Waiting.Remove(path, out var target) && anim != null) target.BeginAnimation(ImageBrush.ImageSourceProperty, anim);
                }));
                System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); // 그림을 합치는 작업은 STA 스레드에서만 된다
        thread.Start();
    }

    /// <summary>장면들을 합쳐 애니메이션을 만든다. 움직이지 않거나 읽을 수 없으면 null.</summary>
    public static ObjectAnimationUsingKeyFrames Build(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            var gif = new GifBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None); // 장면을 한꺼번에 풀어 두지 않는다
            if (gif.Frames.Count < 2) return null;

            int width = Meta(gif.Metadata, "/logscrdesc/Width", gif.Frames[0].PixelWidth);
            int height = Meta(gif.Metadata, "/logscrdesc/Height", gif.Frames[0].PixelHeight);
            double scale = Math.Min(1, (double)MaxPixels / Math.Max(width, height));
            int w = Math.Max(1, (int)(width * scale)), h = Math.Max(1, (int)(height * scale));

            var anim = new ObjectAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            ImageSource canvas = null; // 다음 장면이 그 위에 그려질 바탕
            var at = TimeSpan.Zero;
            foreach (var frame in gif.Frames.Take(MaxFrames))
            {
                var meta = (BitmapMetadata)frame.Metadata;
                var rect = new Rect(Meta(meta, "/imgdesc/Left", 0) * scale, Meta(meta, "/imgdesc/Top", 0) * scale, frame.PixelWidth * scale, frame.PixelHeight * scale);
                var composed = Render(w, h, canvas, frame, rect);
                anim.KeyFrames.Add(new DiscreteObjectKeyFrame(composed, KeyTime.FromTimeSpan(at)));
                at += TimeSpan.FromMilliseconds(Covers.GifDelayMs(Meta(meta, "/grctlext/Delay", 0)));

                canvas = Meta(meta, "/grctlext/Disposal", 0) switch
                {
                    2 => RenderCleared(w, h, composed, rect), // 그 자리를 비운다
                    3 => canvas,                              // 이전 장면으로 되돌린다
                    _ => composed,
                };
            }
            anim.Duration = at;
            anim.Freeze();
            return anim;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
        {
            App.Log("GIF 커버 읽기 실패: " + e.Message);
            return null;
        }
    }

    static int Meta(ImageMetadata metadata, string query, int fallback)
    {
        try
        {
            if (metadata is BitmapMetadata m && m.ContainsQuery(query)) return Convert.ToInt32(m.GetQuery(query));
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or FormatException or ArgumentException) { }
        return fallback;
    }

    static ImageSource Render(int w, int h, ImageSource canvas, ImageSource frame, Rect rect)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (canvas != null) dc.DrawImage(canvas, new Rect(0, 0, w, h));
            dc.DrawImage(frame, rect);
        }
        return Bake(w, h, dv);
    }

    static ImageSource RenderCleared(int w, int h, ImageSource composed, Rect rect)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, w, h)), new RectangleGeometry(rect)));
            dc.DrawImage(composed, new Rect(0, 0, w, h));
            dc.Pop();
        }
        return Bake(w, h, dv);
    }

    static ImageSource Bake(int w, int h, Visual visual)
    {
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}
