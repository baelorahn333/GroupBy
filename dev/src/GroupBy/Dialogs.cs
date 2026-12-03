using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GroupBy;

/// <summary>작은 대화상자 (이름 입력, 확인, 안내).</summary>
static class Dlg
{
    static ThemedWindow Make(string title, double width, out StackPanel body)
    {
        var w = new ThemedWindow { Width = width, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        body = new StackPanel { Margin = new Thickness(24, 22, 24, 20) };
        var t = Ui.Label(title, 16, Ui.Text, FontWeights.Medium);
        t.Margin = new Thickness(0, 0, 0, 14);
        body.Children.Add(t);
        w.Shell.Child = body;
        w.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource is not TextBox) w.DragMove(); };
        w.KeyDown += (s, e) => { if (e.Key == Key.Escape) w.Close(); };
        return w;
    }

    static StackPanel Buttons(params Border[] btns)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        foreach (var b in btns) { b.Margin = new Thickness(8, 0, 0, 0); sp.Children.Add(b); }
        return sp;
    }

    static TextBlock Message(string text)
    {
        var m = Ui.Label(text, 13, Ui.SubText);
        m.TextWrapping = TextWrapping.Wrap;
        m.TextTrimming = TextTrimming.None;
        return m;
    }

    public static string Input(string title, string initial = "", string note = null)
    {
        string result = null;
        var w = Make(title, 360, out var body);
        if (note != null)
        {
            var help = Message(note);
            help.Margin = new Thickness(0, 0, 0, 12);
            body.Children.Add(help);
        }
        var tb = Ui.Input(initial);
        body.Children.Add(tb);
        void Ok() { if (!string.IsNullOrWhiteSpace(tb.Text)) { result = tb.Text.Trim(); w.Close(); } }
        tb.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Ok(); } };
        body.Children.Add(Buttons(Ui.Pill("취소", false, w.Close), Ui.Pill("확인", true, Ok)));
        w.Loaded += (s, e) => { w.Activate(); tb.Focus(); tb.SelectAll(); };
        w.ShowDialog();
        return result;
    }

    public static bool Confirm(string title, string message, string ok = "확인")
    {
        bool result = false;
        var w = Make(title, 380, out var body);
        body.Children.Add(Message(message));
        body.Children.Add(Buttons(Ui.Pill("취소", false, w.Close), Ui.Pill(ok, true, () => { result = true; w.Close(); })));
        w.Loaded += (s, e) => w.Activate();
        w.ShowDialog();
        return result;
    }

    /// <summary>여러 버튼 중 하나를 고른다. 고른 번호를, 닫으면 -1을 돌려준다. 맨 끝 버튼이 강조된다.</summary>
    public static int Choose(string title, string message, params string[] options)
    {
        int result = -1;
        var w = Make(title, 400, out var body);
        body.Children.Add(Message(message));
        var btns = new Border[options.Length];
        for (int i = 0; i < options.Length; i++)
        {
            int n = i;
            btns[i] = Ui.Pill(options[i], i == options.Length - 1, () => { result = n; w.Close(); });
        }
        body.Children.Add(Buttons(btns));
        w.Loaded += (s, e) => w.Activate();
        w.ShowDialog();
        return result;
    }

    public static void Info(string message, string title = "GroupBy")
    {
        var w = Make(title, 380, out var body);
        body.Children.Add(Message(message));
        body.Children.Add(Buttons(Ui.Pill("확인", true, w.Close)));
        w.Loaded += (s, e) => w.Activate();
        w.ShowDialog();
    }
}
