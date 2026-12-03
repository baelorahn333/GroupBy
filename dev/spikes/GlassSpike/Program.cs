// Group by 실험 프로그램 (본 앱에 들어가지 않음).
//   GlassSpike taskbar [alpha]   작업표시줄에 #A0BDDB 아크릴. Enter로 원상복구.
//   GlassSpike explorer          열린 탐색기 창에 DWM 아크릴. Enter로 원상복구.
//   GlassSpike pipe-bench [n]    이 exe를 n번 실행해 "시작 → 신호 도착" 시간을 잰다.
//   GlassSpike pipe-client       (bench가 부름) 시작 시각을 파이프로 보낸다.
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

const uint Tint = 0xA0BDDB; // RGB

switch (args.FirstOrDefault())
{
    case "taskbar": Taskbar(args.Length > 1 ? double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 0.1, args.Length > 2 ? int.Parse(args[2]) : 0, args.Length > 3 ? int.Parse(args[3]) : 4); break;
    case "explorer": Explorer(); break;
    case "pipe-bench": PipeBench(args.Length > 1 ? int.Parse(args[1]) : 10); break;
    case "pipe-client": PipeClient(); break;
    default: Console.WriteLine("usage: taskbar [alpha] | explorer | pipe-bench [n]"); break;
}

static void Taskbar(double alpha, int seconds, int state)
{
    uint abgr = ((uint)Math.Round(alpha * 255) << 24) | ((Tint & 0xFF) << 16) | (Tint & 0xFF00) | ((Tint >> 16) & 0xFF);
    var applied = new HashSet<IntPtr>();
    int reapplies = 0;

    void ApplyAll(string why)
    {
        foreach (var h in Win.TaskbarWindows())
        {
            Win.SetAccent(h, state, abgr);
            applied.Add(h);
        }
        reapplies++;
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} apply #{reapplies} ({why}) windows={applied.Count}");
    }

    ApplyAll("start");
    var tray = Win.FindWindow("Shell_TrayWnd", null);
    Win.GetWindowThreadProcessId(tray, out uint pid);
    Win.WinEventProc proc = (hook, ev, hwnd, idObj, idChild, thread, time) =>
    {
        if (idObj == 0 && applied.Contains(hwnd)) ApplyAll($"event 0x{ev:X}");
    };
    var hookHandle = Win.SetWinEventHook(0x8002, 0x800B, IntPtr.Zero, proc, pid, 0, 0);
    Console.WriteLine($"hook={(hookHandle != IntPtr.Zero)}  시작 메뉴 열고 닫기, 창 최대화 등을 해 보세요. Enter = 원상복구");

    var lastTick = Environment.TickCount64; var startTick = lastTick;
    while (true)
    {
        Win.PumpOnce();
        if (seconds > 0 ? Environment.TickCount64 - startTick > seconds * 1000L : Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Enter) break;
        if (Environment.TickCount64 - lastTick > 1000)
        {
            lastTick = Environment.TickCount64;
            if (Win.TaskbarWindows().Any(h => !applied.Contains(h))) ApplyAll("new taskbar");
            else foreach (var h in applied) Win.SetAccent(h, state, abgr);
        }
        Thread.Sleep(10);
    }
    Win.UnhookWinEvent(hookHandle);
    foreach (var h in applied) Win.SetAccent(h, 0, 0);
    Console.WriteLine($"원상복구 완료. event 재적용 {reapplies - 1}회");
    GC.KeepAlive(proc);
}

static void Explorer()
{
    var wins = Win.WindowsOfClass("CabinetWClass");
    Console.WriteLine($"탐색기 창 {wins.Count}개");
    uint border = ((Tint & 0xFF) << 16) | (Tint & 0xFF00) | ((Tint >> 16) & 0xFF); // COLORREF = 0x00BBGGRR
    foreach (var h in wins)
    {
        int dark = 1, backdrop = 3;
        Console.WriteLine($"  0x{h:X}: dark=0x{Win.Dwm(h, 20, dark):X8} backdrop=0x{Win.Dwm(h, 38, backdrop):X8} border=0x{Win.DwmU(h, 34, border):X8}");
    }
    Console.WriteLine("Enter = 원상복구");
    Console.ReadLine();
    foreach (var h in wins) { Win.Dwm(h, 38, 0); Win.DwmU(h, 34, 0xFFFFFFFF); }
    Console.WriteLine("원상복구 완료");
}

static void PipeBench(int n)
{
    var exe = Environment.ProcessPath!;
    var results = new List<double>();
    for (int i = 0; i < n; i++)
    {
        using var server = new NamedPipeServerStream("GroupBy.Spike", PipeDirection.In);
        Process.Start(new ProcessStartInfo(exe, "pipe-client") { UseShellExecute = false, CreateNoWindow = true });
        server.WaitForConnection();
        using var r = new StreamReader(server, Encoding.UTF8);
        long startUtc = long.Parse(r.ReadLine()!);
        double ms = (DateTime.UtcNow.Ticks - startUtc) / 10000.0;
        results.Add(ms);
        Console.WriteLine($"run {i + 1}: {ms:F0} ms");
    }
    Console.WriteLine($"평균 {results.Average():F0} ms, 최대 {results.Max():F0} ms");
}

static void PipeClient()
{
    long start = Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks;
    using var c = new NamedPipeClientStream(".", "GroupBy.Spike", PipeDirection.Out);
    c.Connect(2000);
    using var w = new StreamWriter(c, Encoding.UTF8);
    w.WriteLine(start);
}

static class Win
{
    [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags; public uint Color; public int Anim; }
    [StructLayout(LayoutKind.Sequential)] struct CompData { public int Attr; public IntPtr Data; public int Size; }
    [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }

    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref CompData d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string? cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? name);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern bool PeekMessage(out Msg m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref Msg m);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref Msg m);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")] static extern int DwmSetWindowAttributeU(IntPtr h, int attr, ref uint v, int size);

    delegate bool EnumProc(IntPtr h, IntPtr l);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObj, int idChild, uint thread, uint time);

    public static void SetAccent(IntPtr h, int state, uint abgr)
    {
        var p = new AccentPolicy { State = state, Flags = 2, Color = abgr };
        var mem = Marshal.AllocHGlobal(Marshal.SizeOf(p));
        Marshal.StructureToPtr(p, mem, false);
        var d = new CompData { Attr = 19, Data = mem, Size = Marshal.SizeOf(p) };
        SetWindowCompositionAttribute(h, ref d);
        Marshal.FreeHGlobal(mem);
    }

    public static List<IntPtr> TaskbarWindows()
    {
        var list = new List<IntPtr>();
        var main = FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) list.Add(main);
        IntPtr after = IntPtr.Zero;
        while ((after = FindWindowEx(IntPtr.Zero, after, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) list.Add(after);
        return list;
    }

    public static List<IntPtr> WindowsOfClass(string cls)
    {
        var list = new List<IntPtr>();
        var sb = new StringBuilder(256);
        EnumWindows((h, _) => { sb.Clear(); GetClassName(h, sb, 256); if (sb.ToString() == cls) list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    public static void PumpOnce()
    {
        while (PeekMessage(out var m, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref m); DispatchMessage(ref m); }
    }

    public static int Dwm(IntPtr h, int attr, int v) => DwmSetWindowAttribute(h, attr, ref v, 4);
    public static int DwmU(IntPtr h, int attr, uint v) => DwmSetWindowAttributeU(h, attr, ref v, 4);
}
