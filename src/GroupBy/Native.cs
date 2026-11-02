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
    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }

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
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);

    /// <summary>마우스 위치 (화면 픽셀)</summary>
    public static (int X, int Y) CursorPos() => GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);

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

    [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags; public uint Color; public int Anim; }
    [StructLayout(LayoutKind.Sequential)] struct CompData { public int Attr; public IntPtr Data; public int Size; }
    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref CompData d);

    /// <summary>
    /// 우리 창 뒤를 흐리게 하고 그 위에 우리가 고른 색(argb)을 깐다. 모서리는 윈도우가 둥글게 깎는다.
    /// (윈도우 기본 아크릴은 회색이 진해서 쓰지 않는다)
    /// </summary>
    public static bool ApplyGlass(IntPtr h, uint argb, bool blur)
    {
        int round = 2;
        DwmSetWindowAttribute(h, 33, ref round, 4); // DWMWA_WINDOW_CORNER_PREFERENCE = ROUND
        uint abgr = (argb & 0xFF000000) | ((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF);
        var p = new AccentPolicy { State = blur ? 4 /*ACRYLICBLURBEHIND*/ : 2 /*TRANSPARENTGRADIENT: 흐림 없이 색만*/, Flags = 2, Color = abgr };
        var mem = Marshal.AllocHGlobal(Marshal.SizeOf(p));
        try
        {
            Marshal.StructureToPtr(p, mem, false);
            var d = new CompData { Attr = 19 /*WCA_ACCENT_POLICY*/, Data = mem, Size = Marshal.SizeOf(p) };
            return SetWindowCompositionAttribute(h, ref d) != 0;
        }
        finally { Marshal.FreeHGlobal(mem); }
    }

    public class WinInfo { public IntPtr H; public uint Pid; public bool Min; }

    /// <summary>화면에 보이는 일반 창 목록 (위에 있는 창부터). ImS에서 가져옴.</summary>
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
