using System.Runtime.InteropServices;

namespace GroupBy;

/// <summary>Win32 함수 모음.</summary>
static class Native
{
    public const int WM_HOTKEY = 0x0312;
    public const int EmergencyKeyId = 0x6B1;
    const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000, VK_Q = 0x51;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    /// <summary>마우스 위치 (화면 픽셀)</summary>
    public static (int X, int Y) CursorPos() => GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);

    public static bool RegisterEmergencyKey(IntPtr hwnd) =>
        RegisterHotKey(hwnd, EmergencyKeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_Q);

    public static void UnregisterEmergencyKey(IntPtr hwnd) => UnregisterHotKey(hwnd, EmergencyKeyId);
}
