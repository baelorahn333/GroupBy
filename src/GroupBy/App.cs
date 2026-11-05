using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace GroupBy;

/// <summary>프로그램 전체 상태: 설정, 패널 신호, 비상 복구 키, 자동 시작.</summary>
static class App
{
    public static Paths P { get; private set; } = Paths.Default;
    public static Config Cfg { get; private set; } = new();

    /// <summary>패널을 열거나 닫으라는 신호 (마우스 위치, 화면 픽셀)</summary>
    public static event Action<int, int> TogglePanel;

    /// <summary>프로그램이 끝나기 직전 (열린 창 닫기 등)</summary>
    public static event Action Closing;

    static UndoLog _undo;
    /// <summary>최근 옮기기 기록</summary>
    public static UndoLog Undo => _undo ??= new UndoLog(P.UndoFile);

    static HwndSource _msgWindow;
    static CancellationTokenSource _cts;

    /// <summary>GROUPBY_DATA 환경 변수가 있으면 그 폴더를 쓰는 시험 모드 (실제 설정을 건드리지 않음)</summary>
    static readonly string TestDataDir = Environment.GetEnvironmentVariable("GROUPBY_DATA");
    public static bool TestMode => !string.IsNullOrEmpty(TestDataDir);

    public static void Start(bool background)
    {
        if (TestMode) P = new Paths(TestDataDir);
        P.EnsureDirs();
        if (File.Exists(P.FlagFile)) Log("이전 실행이 정상적으로 종료되지 않았습니다.");
        File.WriteAllText(P.FlagFile, DateTime.Now.ToString("s"));

        bool settingsMissing = !File.Exists(P.ConfigFile);
        Cfg = Store.Load(P, out bool settingsBroken);
        if (!settingsBroken) Covers.Cleanup(Cfg, P.CoversDir);
        ApplySkin();
        SystemEvents.UserPreferenceChanged += (s, e) => { if (e.Category == UserPreferenceCategory.General) ApplySkin(); };
        RemoveOldAutostart();

        _msgWindow = new HwndSource(new HwndSourceParameters("GroupBy.Msg") { Width = 0, Height = 0, WindowStyle = 0 });
        _msgWindow.AddHook(WndProc);
        if (!Native.RegisterEmergencyKey(_msgWindow.Handle)) Log("Ctrl+Alt+Q를 등록할 수 없습니다. 다른 프로그램에서 사용 중입니다.");

        RefreshDrives();

        _cts = new CancellationTokenSource();
        _ = Task.Run(() => PipeLoop(_cts.Token));
        if (settingsBroken && settingsMissing)
        {
            Dlg.Info("설정 파일이 없어 직전 저장본으로 시작합니다. 처음부터 시작하려면 프로그램을 끄고 config.json과 config.json.bak 파일을 삭제하십시오.");
            Save(); // 다음 실행에서 다시 묻지 않게 한다
        }
        else if (settingsBroken) Dlg.Info("설정 파일을 읽을 수 없어 직전 저장본 또는 기본 설정으로 시작합니다. 읽지 못한 설정은 config.json.broken 파일로 보관합니다.");

        if (!background)
        {
            var (x, y) = Native.CursorPos();
            RaiseToggle(x, y);
        }
    }

    /// <summary>지금 연결된 외장 저장소</summary>
    public static IReadOnlyList<ExternalDrive> Drives { get; private set; } = Array.Empty<ExternalDrive>();

    /// <summary>외장 저장소가 연결되거나 해제되었을 때 (화면 스레드)</summary>
    public static event Action DrivesChanged;

    static int _driveScan;

    /// <summary>드라이브 확인은 잠든 디스크를 기다릴 수 있어 뒤에서 한다. 연속으로 불리면 마지막 것만 반영한다.</summary>
    public static void RefreshDrives(int delayMs = 0)
    {
        int scan = ++_driveScan;
        var ui = Application.Current?.Dispatcher;
        if (ui == null) return;
        _ = Task.Run(async () =>
        {
            if (delayMs > 0) await Task.Delay(delayMs);
            var found = ScanDrives();
            _ = ui.BeginInvoke(new Action(() =>
            {
                if (scan != _driveScan || found.SequenceEqual(Drives)) return;
                Drives = found;
                DrivesChanged?.Invoke();
            }));
        });
    }

    static List<ExternalDrive> ScanDrives()
    {
        var found = new List<ExternalDrive>();
        var system = Path.GetPathRoot(Environment.SystemDirectory);
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (string.Equals(d.Name, system, StringComparison.OrdinalIgnoreCase)) continue;
                if (d.DriveType is not (DriveType.Removable or DriveType.Fixed)) continue; // 끊긴 네트워크 드라이브에서 기다리지 않는다
                if (ExternalDrives.IsExternal(d.DriveType, Native.BusTypeOf(d.Name)) && d.IsReady)
                    found.Add(new ExternalDrive(Native.VolumeId(d.Name) ?? d.Name, d.Name, d.VolumeLabel));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("드라이브 확인 실패: " + e.Message); }
        }
        return found;
    }

    /// <summary>스킨을 적용한다. "taskbar"면 지금 윈도우 작업표시줄 색을 읽어서 맞춘다.</summary>
    static void ApplySkin()
    {
        GroupPanel.CloseCurrent();
        Ui.Apply(Cfg.Skin == Skins.TaskbarId ? TaskbarSkin() : Skins.Resolve(Cfg.Skin, P));
    }

    static Skin TaskbarSkin()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        bool light = k?.GetValue("SystemUsesLightTheme") is int l && l != 0;
        bool accentOnTaskbar = k?.GetValue("ColorPrevalence") is int c && c != 0;
        uint? accent = null;
        if (accentOnTaskbar)
        {
            using var dwm = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (dwm?.GetValue("AccentColor") is int abgr)
            {
                uint v = unchecked((uint)abgr); // 레지스트리는 AABBGGRR 순서
                accent = ((v & 0xFF) << 16) | (v & 0xFF00) | ((v >> 16) & 0xFF);
            }
        }
        return Skins.ForTaskbar(light, accent);
    }

    /// <summary>끌어낼 때 쓰는 임시 .url·바로가기 폴더. 프로그램이 끝날 때 지운다.</summary>
    public static string DragTempDir { get; } = Path.Combine(Path.GetTempPath(), "GroupByDrag");

    public static void Stop()
    {
        try { if (Directory.Exists(DragTempDir)) Directory.Delete(DragTempDir, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
        if (_msgWindow != null) Native.UnregisterEmergencyKey(_msgWindow.Handle);
        try { File.Delete(P.FlagFile); } catch (IOException) { }
    }

    public static void Save()
    {
        try { Store.Save(Cfg, P); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("설정 저장 실패: " + e.Message); }
    }

    public static void Log(string text)
    {
        try { File.AppendAllText(P.LogFile, DateTime.Now.ToString("s") + " " + text + Environment.NewLine); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Ctrl+Alt+Q: 열린 창을 닫고 바로 끝낸다.</summary>
    public static void EmergencyExit()
    {
        Log("Ctrl+Alt+Q로 종료");
        try { Closing?.Invoke(); } catch (Exception e) { Log(e.ToString()); }
        Application.Current.Shutdown();
    }

    /// <summary>예전 버전이 등록한 자동 시작을 지운다. GroupBy는 아이콘을 눌렀을 때만 실행된다.</summary>
    static void RemoveOldAutostart()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            k?.DeleteValue("GroupBy", false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { Log("자동 시작 삭제 실패: " + e.Message); }
    }

    /// <summary>패널이 닫혀 있는 동안 메모리를 최대한 돌려준다.</summary>
    public static void TrimMemory()
    {
        Icons.ClearCache();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Native.TrimWorkingSet();
    }

    static void RaiseToggle(int x, int y)
    {
        Log($"toggle {x} {y}");
        TogglePanel?.Invoke(x, y);
    }

    static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == Native.EmergencyKeyId)
        {
            handled = true;
            EmergencyExit();
        }
        const int WM_DEVICECHANGE = 0x219, DBT_DEVNODES_CHANGED = 7, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004;
        if (msg == WM_DEVICECHANGE && wParam.ToInt32() is DBT_DEVNODES_CHANGED or DBT_DEVICEARRIVAL or DBT_DEVICEREMOVECOMPLETE)
            RefreshDrives(500); // 드라이브 문자가 잡힐 때까지 잠깐 기다린다
        return IntPtr.Zero;
    }

    static async Task PipeLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(Ipc.PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct);
                using var r = new StreamReader(server, Encoding.UTF8);
                var line = await r.ReadLineAsync(ct);
                if (Ipc.TryParse(line, out var x, out var y))
                    Application.Current?.Dispatcher.BeginInvoke(() => RaiseToggle(x, y));
            }
            catch (OperationCanceledException) { return; }
            catch (IOException e) { Log("신호 받기 오류: " + e.Message); }
        }
    }
}
