using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GroupBy;

/// <summary>작업표시줄 아이콘을 누르면 뜨는 유리 패널: 그룹 목록 화면 ↔ 그룹 안 화면 (시안 Main).</summary>
class GroupPanel : GlassWindow
{
    public const double PanelWidth = 440, Pad = 24;
    const double TileHeight = 152, BoxSize = 100, ItemWidth = 98, ItemHeight = 100, ItemIcon = 52;
    const string DragFormat = "groupby-item";

    static GroupPanel _current;
    static DateTime _lastClosedAt = DateTime.MinValue;

    readonly double _anchorX; // 패널 가운데로 삼을 X (DIP)
    readonly StackPanel _root = new();
    Group _open; // null이면 그룹 목록 화면
    bool _inSettings;

    static Config Cfg => App.Cfg;

    /// <summary>작업표시줄 아이콘을 누를 때마다: 열려 있으면 닫고, 닫혀 있으면 연다.</summary>
    public static void Toggle(int px, int py)
    {
        if (_current is { IsVisible: true }) { _current.Close(); return; }
        // 작업표시줄을 누르는 순간 패널이 먼저 닫혔다면, 이번 신호는 "닫기"였던 것
        if ((DateTime.Now - _lastClosedAt).TotalMilliseconds < 400) return;
        _current = new GroupPanel(px * Native.PixelToDip);
        _current.Show();
        _current.Activate();
    }

    public static void CloseCurrent() => _current?.Close();

    GroupPanel(double anchorX) : base(busy: false)
    {
        _anchorX = anchorX;
        Width = PanelWidth;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -10000; Top = -10000;
        AllowDrop = true;

        var scroll = new ScrollViewer
        {
            Content = _root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = SystemParameters.PrimaryScreenHeight * 0.75,
        };
        _root.Margin = new Thickness(Pad);
        Shell.Child = scroll;

        SizeChanged += (s, e) => Place();
        Deactivated += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (Ui.Busy == 0 && !IsActive && IsVisible) Close();
        }));
        KeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape) { if (_open != null || _inSettings) ShowHome(); else Close(); }
        };
        Closed += (s, e) => { _lastClosedAt = DateTime.Now; if (_current == this) _current = null; };
        DragOver += OnDragOver;
        Drop += OnDrop;

        ShowHome();
    }

    void Place()
    {
        var area = SystemParameters.WorkArea;
        double bottom = area.Bottom;
        if (Native.TaskbarRect() is { } tb && tb.Top > 0) bottom = Math.Min(bottom, tb.Top * Native.PixelToDip);
        Left = Math.Clamp(_anchorX - ActualWidth / 2, area.Left + 12, area.Right - ActualWidth - 12);
        Top = Math.Max(area.Top + 12, bottom - 12 - ActualHeight);
    }

    // ───────── 그룹 목록 화면 ─────────
    public void ShowHome()
    {
        _open = null;
        _inSettings = false;
        _root.Children.Clear();

        var header = new DockPanel { Height = 36, Margin = new Thickness(0, 0, 0, 16) };
        var gear = Ui.Button(Ui.Glyph(Ui.GlyphGear, 18), 36, 36, 10, ShowSettings, "설정");
        DockPanel.SetDock(gear, Dock.Right);
        header.Children.Add(gear);
        header.Children.Add(Ui.Label("Group by", 16, Ui.Text, FontWeights.Medium));
        _root.Children.Add(header);

        var grid = new UniformGrid { Columns = 3 };
        foreach (var g in Cfg.Groups) grid.Children.Add(GroupTile(g));
        grid.Children.Add(NewGroupTile());
        _root.Children.Add(grid);
    }

    FrameworkElement GroupTile(Group g)
    {
        var minis = new UniformGrid { Columns = 2, Rows = 2, Margin = new Thickness(12) };
        foreach (var it in ItemsOf(g).Take(4))
            minis.Children.Add(new Border { Margin = new Thickness(4), Child = Icons.Element(it, 30) });

        var name = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        if (g.IsFolder)
        {
            var folder = Ui.Glyph(Ui.GlyphFolder, 13, 2);
            folder.Margin = new Thickness(0, 0, 5, 0);
            name.Children.Add(folder);
        }
        var label = Ui.Label(g.Name, 13, Ui.Text);
        label.MaxWidth = 110;
        name.Children.Add(label);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(Ui.GlassBox(BoxSize, BoxSize, Ui.S.TileRadius, minis));
        stack.Children.Add(name);

        var tile = Ui.Button(stack, double.NaN, TileHeight, 14, () => ShowGroup(g), g.IsFolder ? g.FolderPath : null);
        tile.MouseRightButtonUp += (s, e) => { e.Handled = true; GlassMenu.ShowAt(MouseDip(), GroupMenu(g)); };
        return tile;
    }

    FrameworkElement NewGroupTile()
    {
        var box = new Border
        {
            Width = BoxSize, Height = BoxSize, CornerRadius = new CornerRadius(Ui.S.TileRadius),
            BorderBrush = Ui.Border, BorderThickness = new Thickness(1),
            Child = Ui.Glyph(Ui.GlyphPlus, 24, 1.5),
        };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(box);
        var label = Ui.Label("새 그룹", 13, Ui.Text);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(label);
        return Ui.Button(stack, double.NaN, TileHeight, 14, NewGroup, "새 그룹 만들기");
    }

    void NewGroup()
    {
        var name = Dlg.Input("새 그룹 이름", "새 그룹");
        if (name == null) return;
        var g = new Group { Name = name };
        Cfg.Groups.Add(g);
        App.Save();
        ShowGroup(g);
    }

    // ───────── 그룹 안 화면 ─────────
    public void ShowGroup(Group g)
    {
        _open = g;
        _inSettings = false;
        _root.Children.Clear();

        var header = new DockPanel { Height = 36, Margin = new Thickness(0, 0, 0, 12) };
        var back = Ui.Button(Ui.Glyph(Ui.GlyphBack, 18, 2), 36, 36, 10, ShowHome, "그룹 목록으로");
        header.Children.Add(back);
        var title = Ui.Label(g.Name, 16, Ui.Text, FontWeights.Medium);
        title.Margin = new Thickness(8, 0, 0, 0);
        title.Cursor = Cursors.IBeam;
        title.ToolTip = "눌러서 이름 바꾸기";
        title.MouseLeftButtonUp += (s, e) => Rename(g);
        header.Children.Add(title);
        _root.Children.Add(header);

        var items = ItemsOf(g).ToList();
        if (items.Count == 0)
        {
            var empty = Ui.Label("여기로 파일이나 사이트를 끌어다 놓으세요", 13, Ui.SubText);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Margin = new Thickness(0, 24, 0, 24);
            _root.Children.Add(empty);
            return;
        }

        var wrap = new WrapPanel { Width = PanelWidth - Pad * 2 };
        for (int i = 0; i < items.Count; i++) wrap.Children.Add(ItemTile(g, items[i], i));
        _root.Children.Add(wrap);
    }

    FrameworkElement ItemTile(Group g, Item it, int index)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var icon = Icons.Element(it, ItemIcon);
        icon.Margin = new Thickness(0, 0, 0, 8);
        stack.Children.Add(icon);
        var name = Ui.Label(it.Name, 12, Ui.Text);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.MaxWidth = ItemWidth - 8;
        stack.Children.Add(name);

        bool exists = Launcher.Exists(it);
        var tile = Ui.Button(stack, ItemWidth, ItemHeight, 12, () => Open(g, it), exists ? it.Target : "원본을 찾을 수 없어요");
        if (!exists) tile.Opacity = 0.5;
        tile.MouseRightButtonUp += (s, e) => { e.Handled = true; GlassMenu.ShowAt(MouseDip(), ItemMenu(g, it)); };

        if (!g.IsFolder)
        {
            Point? down = null;
            tile.PreviewMouseLeftButtonDown += (s, e) => down = e.GetPosition(tile);
            tile.PreviewMouseMove += (s, e) =>
            {
                if (down is not { } d || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(tile);
                if (Math.Abs(p.X - d.X) < 6 && Math.Abs(p.Y - d.Y) < 6) return;
                down = null;
                DragDrop.DoDragDrop(tile, new DataObject(DragFormat, index), DragDropEffects.Move);
            };
            tile.AllowDrop = true;
            tile.Drop += (s, e) =>
            {
                if (!e.Data.GetDataPresent(DragFormat)) return;
                e.Handled = true;
                MoveItem(g, (int)e.Data.GetData(DragFormat), index);
            };
        }
        return tile;
    }

    void Open(Group g, Item it)
    {
        if (!Launcher.Exists(it))
        {
            if (!g.IsFolder && Dlg.Confirm("찾을 수 없어요", $"'{it.Name}'의 원본이 옮겨졌거나 지워졌어요.\n다시 연결할까요?", "다시 연결")) Reconnect(g, it);
            return;
        }
        Close();
        Launcher.Launch(it);
    }

    void Reconnect(Group g, Item it)
    {
        string path = null;
        if (it.Kind == "folder")
        {
            var d = new OpenFolderDialog { Title = it.Name + " 폴더 다시 연결" };
            if (d.ShowDialog() == true) path = d.FolderName;
        }
        else
        {
            var d = new OpenFileDialog { Title = it.Name + " 다시 연결" };
            if (d.ShowDialog() == true) path = d.FileName;
        }
        if (path == null) return;
        Icons.Forget(it);
        it.Target = path;
        App.Save();
        ShowGroup(g);
    }

    void MoveItem(Group g, int from, int to)
    {
        if (from == to || from < 0 || from >= g.Items.Count) return;
        var it = g.Items[from];
        g.Items.RemoveAt(from);
        g.Items.Insert(Math.Min(to, g.Items.Count), it);
        App.Save();
        ShowGroup(g);
    }

    void Rename(Group g)
    {
        var n = Dlg.Input("그룹 이름", g.Name);
        if (n == null) return;
        g.Name = n;
        App.Save();
        if (_open == g) ShowGroup(g); else ShowHome();
    }

    // ───────── 설정 화면 ─────────
    void ShowSettings()
    {
        _open = null;
        _inSettings = true;
        _root.Children.Clear();

        var header = new DockPanel { Height = 36, Margin = new Thickness(0, 0, 0, 16) };
        header.Children.Add(Ui.Button(Ui.Glyph(Ui.GlyphBack, 18, 2), 36, 36, 10, ShowHome, "그룹 목록으로"));
        var title = Ui.Label("설정", 16, Ui.Text, FontWeights.Medium);
        title.Margin = new Thickness(8, 0, 0, 0);
        header.Children.Add(title);
        _root.Children.Add(header);

        // 왼쪽 = 진하게, 오른쪽 = 투명하게. 색 농도 0.02~0.9 범위를 쓴다.
        const double minAlpha = 0.02, maxAlpha = 0.9;
        var label = new DockPanel();
        var percent = Ui.Label("", 13, Ui.SubText);
        DockPanel.SetDock(percent, Dock.Right);
        label.Children.Add(percent);
        label.Children.Add(Ui.Label("투명도", 13, Ui.Text));
        void ShowPercent() => percent.Text = $"{Math.Round((1 - Cfg.GlassAlpha) * 100)}%";
        ShowPercent();
        _root.Children.Add(label);

        double start = (maxAlpha - Cfg.GlassAlpha) / (maxAlpha - minAlpha);
        _root.Children.Add(Ui.Slider(Math.Clamp(start, 0, 1), v =>
        {
            Cfg.GlassAlpha = Math.Round(maxAlpha - v * (maxAlpha - minAlpha), 2);
            ShowPercent();
            ApplyGlassSettings();
        }, App.Save));

        var blurRow = new DockPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var check = Ui.Label(Cfg.GlassBlur ? "켜짐" : "꺼짐", 13, Ui.SubText);
        DockPanel.SetDock(check, Dock.Right);
        blurRow.Children.Add(check);
        blurRow.Children.Add(Ui.Label("뒤를 흐리게", 13, Ui.Text));
        var blurBtn = Ui.Button(blurRow, double.NaN, 44, 10, () =>
        {
            Cfg.GlassBlur = !Cfg.GlassBlur;
            check.Text = Cfg.GlassBlur ? "켜짐" : "꺼짐";
            ApplyGlassSettings();
            App.Save();
        }, "윈도우의 흐림은 세기를 조절할 수 없어서 켜고 끄기만 돼요");
        blurBtn.Margin = new Thickness(-10, 4, -10, 12);
        _root.Children.Add(blurBtn);

        _root.Children.Add(new Border { Height = 1, Background = Ui.Border, Margin = new Thickness(0, 0, 0, 8) });

        var quit = Ui.Label("Group by 끝내기", 13, Ui.Text);
        quit.Margin = new Thickness(10, 0, 0, 0);
        var quitBtn = Ui.Button(quit, double.NaN, 44, 10, () => Application.Current.Shutdown());
        quitBtn.Margin = new Thickness(-10, 0, -10, 0);
        _root.Children.Add(quitBtn);
    }

    void ApplyGlassSettings()
    {
        Ui.Apply(Ui.S, Cfg.GlassAlpha, Cfg.GlassBlur);
        RefreshGlass();
    }

    // ───────── 메뉴 ─────────
    List<Mi> ItemMenu(Group g, Item it)
    {
        var menu = new List<Mi>
        {
            Mi.Of("열기", () => Open(g, it)),
            Mi.Of("파일 위치 열기", () => Launcher.OpenLocation(it), enabled: it.Kind != "url"),
        };
        if (g.IsFolder) return menu;

        menu.Add(Mi.Of("이름 바꾸기", () =>
        {
            var n = Dlg.Input("이름 바꾸기", it.Name);
            if (n == null) return;
            it.Name = n;
            App.Save();
            ShowGroup(g);
        }));
        var others = Cfg.Groups.Where(x => x != g && !x.IsFolder).ToList();
        if (others.Count > 0)
            menu.Add(Mi.Group("다른 그룹으로 옮기기", others.Select(o => Mi.Of(o.Name, () =>
            {
                g.Items.Remove(it);
                o.Items.Add(it);
                App.Save();
                ShowGroup(g);
            })).ToList()));
        menu.Add(Mi.Line());
        menu.Add(Mi.Of("그룹에서 빼기", () =>
        {
            g.Items.Remove(it);
            App.Save();
            ShowGroup(g);
        }, note: "원본 파일은 그대로 있어요"));
        return menu;
    }

    List<Mi> GroupMenu(Group g) => new()
    {
        Mi.Of("열기", () => ShowGroup(g)),
        Mi.Of("이름 바꾸기", () => Rename(g)),
        Mi.Line(),
        Mi.Of("그룹 지우기", () =>
        {
            if (!Dlg.Confirm("그룹 지우기", $"'{g.Name}' 그룹을 지울까요?\n원본 파일은 지워지지 않아요.", "지우기")) return;
            Cfg.Groups.Remove(g);
            App.Save();
            ShowHome();
        }, note: "원본 파일은 지워지지 않아요"),
    };

    // ───────── 끌어다 놓기 ─────────
    void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DragFormat) ? DragDropEffects.Move
                  : _open is { IsFolder: false } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DragFormat))
        {
            if (_open != null) MoveItem(_open, (int)e.Data.GetData(DragFormat), _open.Items.Count);
            return;
        }
        if (_open is not { IsFolder: false } g) return;
        var items = Launcher.FromDrop(e.Data);
        if (items.Count == 0) return;
        g.Items.AddRange(items);
        App.Save();
        ShowGroup(g);
    }

    // ───────── 도우미 ─────────
    /// <summary>그룹의 항목. 폴더 그룹은 폴더를 직접 읽는다.</summary>
    static IEnumerable<Item> ItemsOf(Group g) =>
        g.IsFolder ? FolderOps.List(g.FolderPath).Select(Launcher.FromPath) : g.Items;

    static Point MouseDip()
    {
        var (x, y) = Native.CursorPos();
        return new Point(x * Native.PixelToDip, y * Native.PixelToDip);
    }
}
