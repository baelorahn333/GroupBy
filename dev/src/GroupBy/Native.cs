using System.Runtime.InteropServices;
using System.Text;

namespace GroupBy;

/// <summary>Win32 함수 모음.</summary>
static class Native
{
    public const int WM_HOTKEY = 0x0312;
    public const int EmergencyKeyId = 0x6B1;
    const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000, VK_Q = 0x51;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam; }

    delegate bool EnumProc(IntPtr h, IntPtr l);

    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr process);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    /// <summary>마우스 위치 (화면 픽셀)</summary>
    public static (int X, int Y) CursorPos() => GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);

    /// <summary>지금 앞에 있는 창의 종류 이름</summary>
    public static string ForegroundClass()
    {
        var sb = new StringBuilder(256);
        GetClassName(GetForegroundWindow(), sb, 256);
        return sb.ToString();
    }

    public static void TrimWorkingSet() => EmptyWorkingSet(GetCurrentProcess());

    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    const uint LVM_GETSELECTEDCOUNT = 0x1032, SMTO_ABORTIFHUNG = 0x2;

    /// <summary>바탕화면에서 선택된 아이콘 수. 바탕화면 목록을 찾지 못하면 -1.</summary>
    public static int DesktopSelectedCount()
    {
        // 바탕화면 아이콘 목록: Progman 또는 WorkerW 아래 SHELLDLL_DefView 아래 SysListView32
        IntPtr view = FindWindowEx(FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
        if (view == IntPtr.Zero)
            EnumWindows((h, l) =>
            {
                var cls = new StringBuilder(32);
                GetClassName(h, cls, 32);
                if (!FocusRule.IsDesktop(cls.ToString())) return true; // 파일 열기 창에도 같은 목록이 있으므로 바탕화면 창만 본다
                var v = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (v == IntPtr.Zero) return true;
                view = v;
                return false;
            }, IntPtr.Zero);
        var list = view == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
        if (list == IntPtr.Zero) return -1;
        return SendMessageTimeout(list, LVM_GETSELECTEDCOUNT, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 100, out var n) == IntPtr.Zero ? -1 : (int)n;
    }

    /// <summary>마우스 아래 최상위 창과 그 종류 이름</summary>
    public static (IntPtr Window, string Class) WindowAtCursor()
    {
        GetCursorPos(out var p);
        var root = GetAncestor(WindowFromPoint(p), 2 /*GA_ROOT*/);
        var sb = new StringBuilder(256);
        GetClassName(root, sb, 256);
        return (root, sb.ToString());
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider { [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj); }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser { [PreserveSig] int GetWindow(out IntPtr h); }

    /// <summary>탐색기 창의 활성 탭 (맨 위에 있는 탭)</summary>
    public static IntPtr ActiveTab(IntPtr window) => FindWindowEx(window, IntPtr.Zero, "ShellTabWindowClass", null);

    /// <summary>Shell.Application 창 하나가 속한 탭. 알 수 없으면 0.</summary>
    public static IntPtr TabOf(object shellWindow)
    {
        try
        {
            var id = typeof(IShellBrowser).GUID;
            if (((IServiceProvider)shellWindow).QueryService(ref id, ref id, out var browser) == 0 && ((IShellBrowser)browser).GetWindow(out var tab) == 0) return tab;
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { }
        return IntPtr.Zero;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")] static extern int GetExStyle(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLong")] static extern int SetExStyle(IntPtr h, int index, int value);

    /// <summary>마우스 입력을 받지 않고 아래 창으로 통과시킨다.</summary>
    public static void MakeClickThrough(IntPtr h) => SetExStyle(h, -20 /*GWL_EXSTYLE*/, GetExStyle(h, -20) | 0x20 /*WS_EX_TRANSPARENT*/ | 0x80000 /*WS_EX_LAYERED*/);

    public static bool LeftButtonDown() => (GetAsyncKeyState(0x01) & 0x8000) != 0;

    /// <summary>화면 픽셀 → WPF 단위(DIP) 배율</summary>
    public static double PixelToDip => 96.0 / Math.Max(96u, GetDpiForSystem());

    public static bool RegisterEmergencyKey(IntPtr hwnd) =>
        RegisterHotKey(hwnd, EmergencyKeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_Q);

    public static void UnregisterEmergencyKey(IntPtr hwnd) => UnregisterHotKey(hwnd, EmergencyKeyId);

    /// <summary>두 번째 실행이 첫 실행에게 "앞으로 나와도 돼"라고 허락한다.</summary>
    public static void AllowAnyForeground() => AllowSetForegroundWindow(-1);

    /// <summary>작업표시줄 위치 (화면 픽셀). 자동 숨김이어도 보일 때의 위치를 준다.</summary>
    public static RECT? TaskbarRect()
    {
        var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        return SHAppBarMessage(5 /*ABM_GETTASKBARPOS*/, ref d) != IntPtr.Zero ? d.rc : null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    /// <summary>휴지통으로 보낸다. 휴지통에 못 들어가는 항목은 윈도우가 영구 삭제 경고를 띄운다. 0이면 성공.</summary>
    public static int RecycleWithWarning(string path, out bool aborted)
    {
        const uint FO_DELETE = 3;
        const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_WANTNUKEWARNING = 0x4000;
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = path + "\0\0", // 목록 끝 표시
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_WANTNUKEWARNING,
        };
        var code = SHFileOperation(ref op);
        aborted = op.fAnyOperationsAborted;
        return code;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetVolumeNameForVolumeMountPoint(string mountPoint, System.Text.StringBuilder name, uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, byte[] input, uint inputSize, byte[] output, uint outputSize, out uint returned, IntPtr overlapped);

    /// <summary>드라이브 문자가 바뀌어도 그대로인 볼륨 번호. 모르면 null.</summary>
    public static string VolumeId(string root)
    {
        var name = new System.Text.StringBuilder(64);
        return GetVolumeNameForVolumeMountPoint(root, name, (uint)name.Capacity) ? name.ToString() : null;
    }

    /// <summary>드라이브의 연결 방식 (7 = USB). 모르면 null. 드라이브 내용은 읽지 않는다.</summary>
    public static int? BusTypeOf(string root)
    {
        const uint ShareReadWrite = 3, OpenExisting = 3, IoctlStorageQueryProperty = 0x2D1400;
        using var device = CreateFile(@"\\.\" + root.TrimEnd('\\'), 0, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (device.IsInvalid) return null;
        var query = new byte[12]; // StorageDeviceProperty, PropertyStandardQuery
        var descriptor = new byte[512];
        if (!DeviceIoControl(device, IoctlStorageQueryProperty, query, (uint)query.Length, descriptor, (uint)descriptor.Length, out var returned, IntPtr.Zero) || returned < 32) return null;
        return BitConverter.ToInt32(descriptor, 28); // STORAGE_DEVICE_DESCRIPTOR.BusType
    }

    /// <summary>윈도우 11 둥근 모서리</summary>
    public static void RoundCorners(IntPtr h)
    {
        int round = 2;
        DwmSetWindowAttribute(h, 33, ref round, 4); // DWMWA_WINDOW_CORNER_PREFERENCE = ROUND
    }

    public class WinInfo { public IntPtr H; public uint Pid; public bool Min; }

    /// <summary>화면에 보이는 일반 창 목록 (위에 있는 창부터).</summary>
    public static List<WinInfo> TopWindows()
    {
        var res = new List<WinInfo>();
        EnumWindows((h, l) =>
        {
            if (!IsWindowVisible(h) && !IsIconic(h)) return true;
            if (GetWindowTextLength(h) == 0) return true;
            int ex = GetWindowLong(h, -20);
            if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true;   // 도구 창 제외
            if (GetWindow(h, 4) != IntPtr.Zero) return true;              // 소유된 창 제외
            int cloaked = 0;
            if (DwmGetWindowAttribute(h, 14, ref cloaked, 4) == 0 && cloaked != 0) return true;
            GetWindowThreadProcessId(h, out var pid);
            res.Add(new WinInfo { H = h, Pid = pid, Min = IsIconic(h) });
            return true;
        }, IntPtr.Zero);
        return res;
    }

    /// <summary>창을 앞으로 가져온다. 최소화돼 있으면 되살린다.</summary>
    public static void BringToFront(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9); // SW_RESTORE
        keybd_event(0x12, 0, 0, UIntPtr.Zero);  // Alt: 포커스 이동 제한 풀기
        keybd_event(0x12, 0, 2, UIntPtr.Zero);
        SetForegroundWindow(h);
    }
}
