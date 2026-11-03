using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace GroupBy;

/// <summary>항목 열기(이미 열린 창이면 그 창으로), 위치 열기, 끌어온 데이터를 항목으로 (ImS에서 가져옴).</summary>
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

    /// <summary>바탕화면·문서처럼 지우면 안 되는 폴더인가</summary>
    public static bool IsProtectedFolder(string path) => FolderOps.IsProtectedFolder(path, SpecialFolders);

    /// <summary>파일이나 폴더를 휴지통으로 보낸다 (영구 삭제하지 않음). 실패하면 이유를, 성공하면 null을 돌려준다.</summary>
    public static string Recycle(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            else
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            return null;
        }
        catch (OperationCanceledException) { return "취소되었습니다."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return e.Message; }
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
