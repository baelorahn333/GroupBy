using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GroupBy;

/// <summary>메뉴 한 줄</summary>
class Mi
{
    public string Text;
    public string Note;   // 아래 작은 설명
    public Action Act;
    public List<Mi> Sub;
    public bool Sep;
    public bool Check;
    public bool Enabled = true;

    public static Mi Line() => new() { Sep = true };
    public static Mi Of(string text, Action act, bool check = false, bool enabled = true, string note = null) =>
        new() { Text = text, Act = act, Check = check, Enabled = enabled, Note = note };
    public static Mi Group(string text, List<Mi> sub) => new() { Text = text, Sub = sub };
}

/// <summary>유리 오른쪽 클릭 메뉴 (ImS에서 가져옴).</summary>
class GlassMenu : GlassWindow
{
    readonly List<Mi> _items;
    readonly GlassMenu _parent;
    GlassMenu _child;
    readonly double _x, _y;

    GlassMenu(List<Mi> items, double x, double y, GlassMenu parent)
    {
        _items = items; _x = x; _y = y; _parent = parent;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -10000; Top = -10000;
        Build();
        Loaded += (s, e) => Place();
        Deactivated += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(CheckClose));
        KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) CloseTree(); };
    }

    /// <summary>화면 위치(DIP)에 메뉴를 띄운다.</summary>
    public static void ShowAt(Point dip, List<Mi> items)
    {
        var m = new GlassMenu(items, dip.X, dip.Y, null);
        m.Show();
        m.Activate();
    }

    void Build()
    {
        var sp = new StackPanel { Margin = new Thickness(6), MinWidth = 220 };
        foreach (var mi in _items)
        {
            if (mi.Sep)
            {
                sp.Children.Add(new Border { Height = 1, Margin = new Thickness(8, 4, 8, 4), Background = Ui.Border });
                continue;
            }
            var g = new Grid { Margin = new Thickness(10, 0, 12, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Ui.Label(mi.Check ? "✓" : "", 13, Ui.Text));

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Ui.Label(mi.Text, 13, mi.Enabled ? Ui.Text : Ui.SubText));
            if (mi.Note != null) text.Children.Add(Ui.Label(mi.Note, 11, Ui.SubText));
            Grid.SetColumn(text, 1);
            g.Children.Add(text);
            if (mi.Sub != null)
            {
                var arrow = Ui.Label("›", 15, Ui.SubText);
                arrow.Margin = new Thickness(16, 0, 0, 0);
                Grid.SetColumn(arrow, 2);
                g.Children.Add(arrow);
            }
            var cap = mi;
            Border row = null;
            row = Ui.Button(g, double.NaN, mi.Note != null ? 48 : 40, 8, () => OnPick(cap, row));
            row.HorizontalAlignment = HorizontalAlignment.Stretch;
            if (!mi.Enabled) row.Opacity = 0.6;
            sp.Children.Add(row);
        }
        Shell.Child = sp;
    }

    void OnPick(Mi mi, FrameworkElement row)
    {
        if (!mi.Enabled) return;
        if (mi.Sub != null)
        {
            _child?.CloseTree();
            var p = row.PointToScreen(new Point(row.ActualWidth, 0));
            _child = new GlassMenu(mi.Sub, p.X * Native.PixelToDip - 4, p.Y * Native.PixelToDip - 6, this);
            _child.Show();
            _child.Activate();
            return;
        }
        Root.CloseTree();
        if (mi.Act != null) Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, mi.Act);
    }

    GlassMenu Root { get { var r = this; while (r._parent != null) r = r._parent; return r; } }

    void CloseTree()
    {
        var c = _child;
        _child = null;
        c?.CloseTree();
        if (IsLoaded) Close();
    }

    void CheckClose()
    {
        if (!IsVisible) return;
        for (var m = Root; m != null; m = m._child)
            if (m.IsActive) return;
        Root.CloseTree();
    }

    void Place()
    {
        double w = ActualWidth, h = ActualHeight;
        var area = SystemParameters.WorkArea;
        double x = _x, y = _y;
        if (x + w > area.Right - 8) x = _parent != null ? _parent.Left - w + 4 : area.Right - w - 8;
        if (y + h > area.Bottom - 8) y = area.Bottom - h - 8;
        Left = Math.Max(area.Left + 8, x);
        Top = Math.Max(area.Top + 8, y);
    }
}
