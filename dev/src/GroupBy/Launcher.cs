using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace GroupBy;

/// <summary>항목 열기(이미 열린 창이면 그 창으로), 위치 열기, 끌어온 데이터를 항목으로.</summary>
static class Launcher
{
    static readonly Dictionary<string, string> ExeCache = new();

    /// <summary>원본이 있는지 (사이트는 항상 있음)</summary>
    public static bool Exists(Item it) => it.Kind switch
    {
        "url" => it.SourceFile == null || File.Exists(it.SourceFile),
        "folder" => Directory.Exists(it.Target),
        _ => File.Exists(it.Target),
    };

    public static void Launch(Item it)
    {
        try
        {
            if (it.Kind == "folder")
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + it.Target + "\"") { UseShellExecute = true });
                return;
            }
            if (FocusRunning(it)) return;
            var psi = new ProcessStartInfo(it.Target) { UseShellExecute = true };
            if (it.Kind != "url")
            {
                var dir = Path.GetDirectoryName(it.Target);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
            }
            Process.Start(psi);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* 사용자가 취소 */ }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            Dlg.Info("열 수 없습니다.\n" + ex.Message);
        }
    }

    public static void OpenLocation(Item it)
    {
        var path = it.SourceFile ?? it.Target;
        if (it.Kind == "url" && it.SourceFile == null) return;
        if (!Exists(it)) { Dlg.Info("원본을 찾을 수 없습니다.\n" + it.Target); return; }
        var args = Directory.Exists(path) ? "\"" + path + "\"" : "/select,\"" + path + "\"";
        Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
    }

    /// <summary>이미 열려 있으면 그 창을 앞으로(최소화돼 있으면 되살려서). 열려 있지 않으면 false.</summary>
    static bool FocusRunning(Item it)
    {
        var key = ExeKey(it);
        if (key == null) return false;
        uint self = (uint)Environment.ProcessId;
        var names = new Dictionary<uint, string>();
        Native.WinInfo pick = null;
        foreach (var w in Native.TopWindows())
        {
            if (w.Pid == self) continue;
            if (!names.TryGetValue(w.Pid, out var n))
            {
                try { n = Process.GetProcessById((int)w.Pid).ProcessName.ToLowerInvariant(); }
                catch (ArgumentException) { n = ""; }
                names[w.Pid] = n;
            }
            if (n != key) continue;
            if (pick == null || (w.Min && !pick.Min)) pick = w;
        }
        if (pick == null) return false;
        Native.BringToFront(pick.H);
        return true;
    }

    /// <summary>바로가기가 가리키는 프로그램 이름 (소문자, .exe 제외). 없으면 null.</summary>
    static string ExeKey(Item it)
    {
        if (it.Kind != "app" || string.IsNullOrEmpty(it.Target)) return null;
        if (ExeCache.TryGetValue(it.Target, out var v)) return v;
        string r = null;
        try
        {
            string p = it.Target;
            if (p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                p = (string)sh.CreateShortcut(p).TargetPath;
            }
            if (!string.IsNullOrEmpty(p) && p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                r = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        ExeCache[it.Target] = r;
        return r;
    }

    static readonly string[] SpecialFolders = new[]
    {
        Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments,
        Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
        Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
    }.Select(Environment.GetFolderPath).Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")).ToArray();

    /// <summary>놓은 위치(화면 픽셀)의 폴더. 아이콘이 하위 폴더 위면 그 폴더. 확실하지 않으면 null (내보내지 않는다).</summary>
    public static string FolderAtPoint(IntPtr window, string windowClass, int x, int y)
    {
        var current = windowClass is "Progman" or "WorkerW"
            ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : ExplorerFolder(window);
        if (string.IsNullOrEmpty(current) || !Directory.Exists(current)) return null;
        return DropResolve.TryFindItem(ElementsAt(x, y), out var name) ? FolderOps.DropTarget(current, name) : null;
    }

    /// <summary>탐색기 창의 활성 탭이 보여 주는 폴더. 내 PC·휴지통처럼 일반 폴더가 아니거나 찾지 못하면 null.</summary>
    static string ExplorerFolder(IntPtr window)
    {
        try
        {
            var tabs = new List<(long, string)>();
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach (dynamic w in shell.Windows())
            {
                if (new IntPtr((long)w.HWND) != window) continue;
                string url = w.LocationURL;
                var path = Uri.TryCreate(url, UriKind.Absolute, out var u) && u.IsFile ? u.LocalPath : null;
                tabs.Add((Native.TabOf((object)w).ToInt64(), path));
            }
            return DropResolve.ActiveTabPath(tabs, Native.ActiveTab(window).ToInt64());
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException)
        {
            App.Log("탐색기 폴더 찾기 실패: " + e.Message);
            return null;
        }
    }

    /// <summary>그 위치의 화면 요소와 바깥쪽 요소들 (안쪽부터). 읽지 못하면 빈 목록.</summary>
    static List<DropNode> ElementsAt(int x, int y)
    {
        var chain = new List<DropNode>();
        try
        {
            var walker = System.Windows.Automation.TreeWalker.ControlViewWalker;
            var e = System.Windows.Automation.AutomationElement.FromPoint(new Point(x, y));
            for (int depth = 0; e != null && depth < 12; depth++)
            {
                var c = e.Current;
                chain.Add(new DropNode(c.ControlType == System.Windows.Automation.ControlType.ListItem, c.ClassName ?? "", c.Name));
                e = walker.GetParent(e);
            }
        }
        catch (Exception e) when (e is System.Windows.Automation.ElementNotAvailableException or System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            App.Log("놓은 위치 읽기 실패: " + e.Message);
        }
        return chain;
    }

    /// <summary>기본 브라우저 exe 경로. 찾지 못하면 null.</summary>
    public static string DefaultBrowser()
    {
        using var choice = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
        if (choice?.GetValue("ProgId") is not string progId) return null;
        using var cmd = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command");
        return cmd?.GetValue(null) is string c && SiteIcon.ExeFromCommand(c) is { } exe && File.Exists(exe) ? exe : null;
    }

    /// <summary>사이트 아이콘(PNG)을 바로 가기에 쓸 .ico로 만든다. 아이콘이 없으면 null.</summary>
    public static string IconFileFor(Item it)
    {
        if (string.IsNullOrEmpty(it.IconPath) || !File.Exists(it.IconPath)) return null;
        try
        {
            var ico = Path.ChangeExtension(it.IconPath, ".ico");
            if (!File.Exists(ico))
            {
                if (Icons.LoadFile(it.IconPath) is not System.Windows.Media.Imaging.BitmapSource src) return null;
                File.WriteAllBytes(ico, SiteIcon.IcoFromPng(File.ReadAllBytes(it.IconPath), src.PixelWidth, src.PixelHeight));
            }
            return ico;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log("아이콘 만들기 실패: " + e.Message);
            return null;
        }
    }

    /// <summary>바탕화면 폴더들 (내 바탕화면, 공용 바탕화면). 시험 모드에서는 시험 폴더만.</summary>
    public static string[] Desktops => App.TestMode
        ? new[] { Path.Combine(App.P.Root, "desktop") }
        : new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) };

    /// <summary>바탕화면·문서처럼 지우면 안 되는 폴더인가</summary>
    public static bool IsProtectedFolder(string path) => FolderOps.IsProtectedFolder(path, SpecialFolders);

    /// <summary>
    /// 파일이나 폴더를 휴지통으로 보낸다. USB·네트워크처럼 휴지통에 못 들어가면 윈도우가 영구 삭제 경고를 띄운다.
    /// 실패하거나 취소하면 이유를, 성공하면 null을 돌려준다.
    /// </summary>
    public static string Recycle(string path)
    {
        var code = Native.RecycleWithWarning(path, out bool aborted);
        if (aborted) return "취소되었습니다.";
        if (code != 0 || File.Exists(path) || Directory.Exists(path)) return $"오류 코드: {code}";
        return null;
    }

    /// <summary>바로가기(.lnk)를 만든다. 실패하면 false.</summary>
    public static bool CreateShortcut(string lnkPath, string target, string args = null, string icon = null)
    {
        try
        {
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic lnk = sh.CreateShortcut(lnkPath);
            lnk.TargetPath = target;
            if (args != null) lnk.Arguments = args;
            if (icon != null) lnk.IconLocation = icon;
            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir)) lnk.WorkingDirectory = dir;
            lnk.Save();
            return true;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or UnauthorizedAccessException)
        {
            App.Log("바로가기 만들기 실패: " + e.Message);
            return false;
        }
    }

    public static Item FromPath(string p)
    {
        if (Directory.Exists(p))
        {
            var n = Path.GetFileName(p.TrimEnd('\\', '/'));
            return new Item { Kind = "folder", Target = p, Name = string.IsNullOrEmpty(n) ? p : n };
        }
        // 폴더 그룹의 .url 파일은 사이트 앱처럼 보여 준다 (실제 파일은 SourceFile로 기억)
        if (p.EndsWith(".url", StringComparison.OrdinalIgnoreCase) && ReadUrlFile(p) is { } web)
            return new Item { Kind = "url", Target = web, Name = Path.GetFileNameWithoutExtension(p), SourceFile = p };

        var ext = Path.GetExtension(p).ToLowerInvariant();
        bool app = ext is ".exe" or ".lnk" or ".bat" or ".cmd" or ".msi";
        return new Item { Kind = app ? "app" : "file", Target = p, Name = app ? Path.GetFileNameWithoutExtension(p) : Path.GetFileName(p) };
    }

    public static Item FromUrl(string url, string name = null)
    {
        if (!SiteIcon.TryNormalizeUrl(url, out var u)) return null;
        var host = u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
        return new Item { Kind = "url", Target = u.ToString(), Name = string.IsNullOrWhiteSpace(name) ? host : name };
    }

    /// <summary>끌어온 데이터(파일, 바로가기, 브라우저 주소)를 항목 목록으로.</summary>
    public static List<Item> FromDrop(IDataObject data)
    {
        var res = new List<Item>();
        if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var f in files)
            {
                if (f.EndsWith(".url", StringComparison.OrdinalIgnoreCase) && ReadUrlFile(f) is { } u && FromUrl(u, Path.GetFileNameWithoutExtension(f)) is { } site)
                    res.Add(site);
                else
                    res.Add(FromPath(f));
            }
            return res;
        }
        string url = null;
        if (data.GetDataPresent("UniformResourceLocatorW") && data.GetData("UniformResourceLocatorW") is MemoryStream ms)
            url = System.Text.Encoding.Unicode.GetString(ms.ToArray()).TrimEnd('\0').Trim();
        if (url == null && data.GetDataPresent(DataFormats.UnicodeText))
            url = ((string)data.GetData(DataFormats.UnicodeText))?.Trim().Split('\r', '\n')[0];
        // 크롬 북마크는 제목도 함께 온다 (없으면 주소로 이름을 정한다)
        string title = data.GetDataPresent("FileGroupDescriptorW") && data.GetData("FileGroupDescriptorW") is MemoryStream fd
            ? SiteIcon.TitleFromDescriptor(fd.ToArray()) : null;
        if (url != null && (url.StartsWith("http://") || url.StartsWith("https://")) && FromUrl(url, title) is { } item)
            res.Add(item);
        return res;
    }

    static string ReadUrlFile(string f)
    {
        try
        {
            return SiteIcon.UrlFromShortcut(File.ReadAllText(f));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }
}
