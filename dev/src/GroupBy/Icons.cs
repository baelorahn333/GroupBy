using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GroupBy;

/// <summary>프로그램/파일/폴더/사이트 아이콘 가져오기.</summary>
static class Icons
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO fi, uint size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImageList
    {
        [PreserveSig] int Add(IntPtr a, IntPtr b, ref int i);
        [PreserveSig] int ReplaceIcon(int i, IntPtr h, ref int pi);
        [PreserveSig] int SetOverlayImage(int a, int b);
        [PreserveSig] int Replace(int i, IntPtr a, IntPtr b);
        [PreserveSig] int AddMasked(IntPtr a, int c, ref int i);
        [PreserveSig] int Draw(IntPtr p);
        [PreserveSig] int Remove(int i);
        [PreserveSig] int GetIcon(int i, int flags, ref IntPtr picon);
    }

    [DllImport("shell32.dll", EntryPoint = "#727")]
    static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

    const uint SHGFI_SYSICONINDEX = 0x4000, SHGFI_USEFILEATTRIBUTES = 0x10;

    static readonly Dictionary<string, ImageSource> Cache = new();

    public static ImageSource ForPath(string path, bool isDir)
    {
        string ext = isDir ? "<dir>" : Path.GetExtension(path).ToLowerInvariant();
        bool perFile = !isDir && ext is ".exe" or ".lnk" or ".ico" or ".url" or ".scr" or "";
        string key = perFile ? "f|" + path.ToLowerInvariant() : "e|" + ext;
        if (Cache.TryGetValue(key, out var hit)) return hit;

        ImageSource img = null;
        try
        {
            var fi = new SHFILEINFO();
            bool exists = isDir ? Directory.Exists(path) : File.Exists(path);
            uint flags = SHGFI_SYSICONINDEX;
            if (!exists || !perFile) flags |= SHGFI_USEFILEATTRIBUTES;
            SHGetFileInfo(isDir && !exists ? "folder" : path, isDir ? 0x10u : 0x80u, ref fi, (uint)Marshal.SizeOf(fi), flags);
            img = FromIndex(fi.iIcon);
        }
        catch (COMException) { }
        img ??= Letter(Path.GetFileName(path));
        Cache[key] = img;
        return img;
    }

    static ImageSource FromIndex(int idx)
    {
        var iid = typeof(IImageList).GUID;
        if (SHGetImageList(2 /*SHIL_EXTRALARGE*/, ref iid, out var il) != 0 || il == null) return null;
        IntPtr h = IntPtr.Zero;
        if (il.GetIcon(idx, 1 /*ILD_TRANSPARENT*/, ref h) != 0 || h == IntPtr.Zero) return null;
        var bs = Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        DestroyIcon(h);
        bs.Freeze();
        return bs;
    }

    /// <summary>글자 아이콘 (사이트 아이콘을 못 받았을 때)</summary>
    public static ImageSource Letter(string name)
    {
        var (letter, color) = SiteIcon.LetterIcon(name);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(Ui.C(color)), null, new Rect(0, 0, 48, 48), 12, 12);
            var ft = new FormattedText(letter, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(Ui.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 22, Brushes.White, 1.0);
            dc.DrawText(ft, new Point(24 - ft.Width / 2, 24 - ft.Height / 2));
        }
        var rtb = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    public static ImageSource LoadFile(string file)
    {
        try
        {
            using var fs = File.OpenRead(file);
            var d = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var f = d.Frames.OrderByDescending(x => x.PixelWidth).First();
            f.Freeze();
            return f;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException or COMException or ArgumentException or InvalidOperationException) { return null; }
    }

    public static ImageSource Get(Item it)
    {
        string key = "i|" + it.Kind + "|" + it.Target + "|" + it.IconPath;
        if (Cache.TryGetValue(key, out var hit)) return hit;
        ImageSource img = it.Kind switch
        {
            "url" => (!string.IsNullOrEmpty(it.IconPath) ? LoadFile(it.IconPath) : null) ?? Letter(it.Name),
            "folder" => ForPath(it.Target, true),
            _ => ForPath(it.Target, false),
        };
        Cache[key] = img;
        return img;
    }

    /// <summary>패널을 닫을 때 아이콘 그림을 메모리에서 내린다.</summary>
    public static void ClearCache()
    {
        Cache.Clear();
        GifCover.Clear();
    }

    public static void ForgetCover(string path)
    {
        if (path != null) Cache.Remove("c|" + path);
    }

    public static void Forget(Item it)
    {
        foreach (var k in Cache.Keys.Where(k => k.StartsWith("i|" + it.Kind + "|" + it.Target)).ToList()) Cache.Remove(k);
    }

    public static FrameworkElement Element(Item it, double size)
    {
        var img = new System.Windows.Controls.Image { Width = size, Height = size, Stretch = Stretch.Uniform, Source = Get(it) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        if (it.Kind == "url" && string.IsNullOrEmpty(it.IconPath)) LoadSiteIcon(it, img);
        if (it.Kind == "file" && Covers.IsImage(it.Target)) LoadThumbnail(it.Target, img);
        return img;
    }

    // ───────── 사진 미리보기 (바탕화면과 같은 윈도우 미리보기) ─────────
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(ThumbSize size, int flags, out IntPtr bitmap); }

    [StructLayout(LayoutKind.Sequential)] struct ThumbSize { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct DibSection
    {
        public int BmType, Width, Height, WidthBytes;
        public short Planes, BitsPixel;
        public IntPtr Bits;
        public int HeaderSize, HeaderWidth, HeaderHeight;
        public short HeaderPlanes, HeaderBits;
        public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        public int Mask1, Mask2, Mask3;
        public IntPtr Section;
        public int Offset;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, ref DibSection dib);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

    const int ThumbnailPixels = 96;
    static readonly SemaphoreSlim ThumbnailSlots = new(4); // 사진이 많아도 컴퓨터가 느려지지 않게 넷씩만 만든다

    /// <summary>파일 아이콘을 먼저 보여 주고, 미리보기가 준비되면 바꿔 끼운다.</summary>
    static async void LoadThumbnail(string path, System.Windows.Controls.Image img)
    {
        var key = "t|" + path;
        if (Cache.TryGetValue(key, out var hit)) { if (hit != null) img.Source = hit; return; }
        await ThumbnailSlots.WaitAsync();
        ImageSource thumb;
        try { thumb = await Task.Run(() => Thumbnail(path, ThumbnailPixels)); }
        finally { ThumbnailSlots.Release(); }
        Cache[key] = thumb;
        if (thumb != null) img.Source = thumb;
    }

    /// <summary>윈도우가 만든 미리보기 그림 (사진 방향도 맞춰 준다). 만들 수 없으면 null.</summary>
    public static ImageSource Thumbnail(string path, int pixels)
    {
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) != 0 || factory == null) return null;
            int made;
            try { made = factory.GetImage(new ThumbSize { X = pixels, Y = pixels }, 0x8 /*SIIGBF_THUMBNAILONLY*/, out bitmap); }
            finally { Marshal.ReleaseComObject(factory); }
            if (made != 0) return null;

            var dib = new DibSection();
            if (GetObject(bitmap, Marshal.SizeOf<DibSection>(), ref dib) == 0 || dib.Bits == IntPtr.Zero || dib.BitsPixel != 32) return null;
            var bytes = new byte[dib.WidthBytes * dib.Height];
            Marshal.Copy(dib.Bits, bytes, 0, bytes.Length);
            if (dib.HeaderHeight > 0) bytes = FlipRows(bytes, dib.WidthBytes, dib.Height); // 아래쪽 줄부터 저장된 그림
            bool hasAlpha = false;
            for (int i = 3; i < bytes.Length && !hasAlpha; i += 4) hasAlpha = bytes[i] != 0;
            var src = BitmapSource.Create(dib.Width, dib.Height, 96, 96, hasAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, bytes, dib.WidthBytes);
            src.Freeze();
            return src;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException or OverflowException) { return null; }
        finally { if (bitmap != IntPtr.Zero) DeleteObject(bitmap); }
    }

    static byte[] FlipRows(byte[] bytes, int stride, int rows)
    {
        var flipped = new byte[bytes.Length];
        for (int y = 0; y < rows; y++) Buffer.BlockCopy(bytes, y * stride, flipped, (rows - 1 - y) * stride, stride);
        return flipped;
    }

    /// <summary>그룹 칸에 채울 대표 사진. 없거나 읽을 수 없으면 null.</summary>
    public static ImageSource Cover(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        var key = "c|" + path;
        if (Cache.TryGetValue(key, out var hit)) return hit;
        var img = Thumbnail(path, 256) ?? LoadFile(path);
        Cache[key] = img;
        return img;
    }

    /// <summary>글자 아이콘을 먼저 보여 주고, 사이트 아이콘을 받으면 바꿔 끼운다.</summary>
    static async void LoadSiteIcon(Item it, System.Windows.Controls.Image img)
    {
        if (!Uri.TryCreate(it.Target, UriKind.Absolute, out var page)) return;
        var path = await SiteApps.FetchIconAsync(page);
        if (path == null) return;
        var src = LoadFile(path);
        if (src == null) return;
        img.Source = src;
        if (it.IconPath != path)
        {
            it.IconPath = path;
            App.Save();
        }
    }
}
