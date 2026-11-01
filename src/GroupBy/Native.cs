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

    /// <summary>윈도우 11 아크릴 배경(진짜 흐림) + 어두운 테두리 + 둥근 모서리. 실패하면 false.</summary>
    public static bool ApplyBackdrop(IntPtr h)
    {
        var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
        DwmExtendFrameIntoClientArea(h, ref m);
        int dark = 1, round = 2, acrylic = 3;
        DwmSetWindowAttribute(h, 20, ref dark, 4);   // DWMWA_USE_IMMERSIVE_DARK_MODE
        DwmSetWindowAttribute(h, 33, ref round, 4);  // DWMWA_WINDOW_CORNER_PREFERENCE = ROUND
        return DwmSetWindowAttribute(h, 38, ref acrylic, 4) == 0; // DWMWA_SYSTEMBACKDROP_TYPE = TRANSIENTWINDOW(acrylic)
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
