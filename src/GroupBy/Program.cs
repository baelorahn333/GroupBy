using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;

namespace GroupBy;

static class Program
{
    const string MutexName = "GroupBy.Single.v1";

    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            // 이미 켜져 있음: 패널을 열라고 알리고 바로 끝낸다 (WPF는 켜지 않는다)
            SendToggle();
            return;
        }
        RunApp(args.Contains("--background", StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Main과 나눠 둔다. 같은 메서드에 있으면 신호만 보내는 실행도 WPF를 불러와 패널이 늦게 뜬다.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void RunApp(bool background)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (s, e) =>
        {
            App.Log(e.Exception.ToString());
            e.Handled = true; // 오류가 나도 프로그램은 계속
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) => App.Log(e.ExceptionObject?.ToString() ?? "unknown");
        app.Startup += (s, e) =>
        {
            App.TogglePanel += GroupPanel.Toggle;
            App.Closing += GroupPanel.CloseCurrent;
            try { App.Start(background); }
            catch (Exception ex)
            {
                App.Log(ex.ToString());
                MessageBox.Show("GroupBy를 시작할 수 없습니다.\n" + ex.Message, "GroupBy");
                app.Shutdown();
            }
        };
        app.Exit += (s, e) => App.Stop();
        app.Run();
    }

    static void SendToggle()
    {
        var (x, y) = Native.CursorPos();
        Native.AllowAnyForeground(); // 사용자가 누른 실행이니, 패널이 앞으로 나올 수 있게 허락
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var c = new NamedPipeClientStream(".", Ipc.PipeName, PipeDirection.Out);
                c.Connect(300);
                using var w = new StreamWriter(c, new UTF8Encoding(false));
                w.WriteLine(Ipc.FormatToggle(x, y));
                return;
            }
            catch (Exception e) when (e is TimeoutException or IOException) { }
        }
    }
}
