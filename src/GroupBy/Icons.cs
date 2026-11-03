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
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException) { return null; }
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
    public static void ClearCache() => Cache.Clear();

    public static void Forget(Item it)
    {
        foreach (var k in Cache.Keys.Where(k => k.StartsWith("i|" + it.Kind + "|" + it.Target)).ToList()) Cache.Remove(k);
    }

    public static FrameworkElement Element(Item it, double size)
    {
        var img = new System.Windows.Controls.Image { Width = size, Height = size, Stretch = Stretch.Uniform, Source = Get(it) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        if (it.Kind == "url" && string.IsNullOrEmpty(it.IconPath)) LoadSiteIcon(it, img);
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
