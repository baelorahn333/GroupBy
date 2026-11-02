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
        if (File.Exists(P.FlagFile)) Log("지난번에 정상적으로 끝나지 않았어요.");
        File.WriteAllText(P.FlagFile, DateTime.Now.ToString("s"));

        Cfg = Store.Load(P);
        ApplySkin();
        SystemEvents.UserPreferenceChanged += (s, e) => { if (e.Category == UserPreferenceCategory.General) ApplySkin(); };
        SetAutostart(Cfg.Autostart);

        _msgWindow = new HwndSource(new HwndSourceParameters("GroupBy.Msg") { Width = 0, Height = 0, WindowStyle = 0 });
        _msgWindow.AddHook(WndProc);
        if (!Native.RegisterEmergencyKey(_msgWindow.Handle)) Log("Ctrl+Alt+Q를 등록하지 못했어요 (다른 프로그램이 사용 중).");

        _cts = new CancellationTokenSource();
        _ = Task.Run(() => PipeLoop(_cts.Token));

        AskImsImport();

        if (!background)
        {
            var (x, y) = Native.CursorPos();
            RaiseToggle(x, y);
        }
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

    /// <summary>컴퓨터를 켤 때 조용히 시작. 개발 중(bin 폴더에서 실행)에는 등록하지 않는다.</summary>
    public static void SetAutostart(bool on)
    {
        var exe = Environment.ProcessPath ?? "";
        if (exe.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (k == null) return;
            if (on) k.SetValue("GroupBy", $"\"{exe}\" --background");
            else k.DeleteValue("GroupBy", false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { Log("자동 시작 설정 실패: " + e.Message); }
    }

    static void RaiseToggle(int x, int y)
    {
        Log($"toggle {x} {y}");
        TogglePanel?.Invoke(x, y);
    }

    static void AskImsImport()
    {
        if (TestMode || Cfg.ImsImportDone || !File.Exists(ImsImport.DefaultPath)) return;
        var answer = MessageBox.Show("ImS에서 쓰던 그룹을 GroupBy로 가져올까요?\nImS 설정은 바뀌지 않아요.", "GroupBy", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes) ImportIms();
        Cfg.ImsImportDone = true;
        Save();
    }

    /// <summary>ImS 그룹을 목록 그룹으로 덧붙인다. 가져온 그룹 수를 돌려준다.</summary>
    public static int ImportIms()
    {
        try
        {
            var groups = ImsImport.Convert(File.ReadAllText(ImsImport.DefaultPath));
            Cfg.Groups.AddRange(groups);
            Save();
            return groups.Count;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log("ImS 가져오기 실패: " + e.Message);
            return 0;
        }
    }

    static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == Native.EmergencyKeyId)
        {
            handled = true;
            EmergencyExit();
        }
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
