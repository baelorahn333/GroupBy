using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GroupBy;

/// <summary>작업표시줄 아이콘을 누르면 뜨는 패널: 그룹 목록 화면 ↔ 그룹 안 화면 (시안 Main).</summary>
partial class GroupPanel : ThemedWindow
{
    const string DragFormat = "groupby-item";
    const string GroupDragFormat = "GroupBy.GroupOrder";
    const string InsideFormat = "GroupBy.Inside"; // 이 패널의 폴더 그룹에서 끈 항목 (경로)
    const double NarrowestWidth = 250, EmptyWidth = 280; // 제목 줄이 들어갈 폭, 그룹이 없을 때 안내가 들어갈 폭

    static GroupPanel _current;
    DateTime _droppedAt = DateTime.MinValue;
    DispatcherTimer _leftTimer;
    bool _busyWhileAway; // 패널이 앞에 없는 동안 묻는 창이나 파일 작업이 있었다
    DateTime _buttonDownAt = DateTime.MinValue;
    static DateTime _lastClosedAt = DateTime.MinValue;

    double _anchorX; // 패널 가운데로 삼을 X (DIP). 위 손잡이로 옮기면 바뀐다
    readonly StackPanel _root = new();
    readonly StackPanel _top = new();    // 스크롤 밖: 제목 줄
    readonly ScrollViewer _scroll = new();
    readonly StackPanel _footer = new(); // 스크롤 밖: 확인 카드, 알림 줄
    Group _open; // null이면 그룹 목록 화면
    bool _atHome = true;
    Group _expandedGroup; // 크게 보기 중인 그룹
    const double ExpandedChromeHeight = 90; // 크게 보기에서 제목 줄과 아래 여백이 차지하는 높이
    const double ExpandedCardHeight = 170; // 이동·복사를 묻는 카드가 보일 자리
    bool _closed;
    int _itemColumns = 4;
    double _itemWidth, _itemHeight; // 아이콘 칸 크기 (크게 보기에서는 더 크다)
    bool Expanded => _open != null && _expandedGroup == _open;
    double _rowStep; // 휠 한 칸에 움직일 높이 (0이면 기본 스크롤)
    const double MissingOpacity = 0.4; // 폴더가 없어진 그룹 칸

    static Config Cfg => App.Cfg;
    static PanelLayout L => PanelLayout.Default;

    /// <summary>작업표시줄 아이콘을 누를 때마다: 열려 있으면 닫고, 닫혀 있으면 연다.</summary>
    public static void Toggle(int px, int py)
    {
        if (_current is { IsVisible: true })
        {
            if (Ui.Busy == 0) _current.Close(); // 묻는 중이거나 파일을 옮기는 중에는 닫지 않는다
            return;
        }
        // 작업표시줄을 누르는 순간 패널이 먼저 닫혔다면, 이번 신호는 "닫기"였던 것
        if ((DateTime.Now - _lastClosedAt).TotalMilliseconds < 400) return;
        _current = new GroupPanel(Cfg.PanelCenterX ?? px * Native.PixelToDip); // 옮겨 둔 자리가 있으면 그 자리에 연다
        _current.Show();
        _current.Activate();
    }

    public static void CloseCurrent() => _current?.Close();

    GroupPanel(double anchorX) : base(busy: false)
    {
        _anchorX = anchorX;
        SetWidth(PanelLayout.Width);
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -10000; Top = -10000;
        AllowDrop = true;

        // 기본 스크롤 막대는 칸 폭을 차지하므로 숨기고, 오른쪽 여백 위에 얇은 막대를 따로 얹는다
        _scroll.Content = _root;
        _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        _root.Margin = new Thickness(PanelLayout.Padding, 0, PanelLayout.Padding, 0);
        _scroll.Margin = new Thickness(0, 0, 0, PanelLayout.Padding); // 아래 여백은 스크롤 밖에 둔다 (다음 행이 잘려 보이지 않게)
        var scrollArea = new Grid();
        scrollArea.Children.Add(_scroll);
        scrollArea.Children.Add(MakeScrollBar());
        scrollArea.PreviewMouseWheel += (s, e) =>
        {
            if (_rowStep <= 0) return;
            e.Handled = true;
            _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - Math.Sign(e.Delta) * _rowStep); // 휠 한 칸에 한 행씩
        };
        _top.Margin = new Thickness(PanelLayout.Padding, PanelLayout.Padding, PanelLayout.Padding, 0);
        DockPanel.SetDock(_top, Dock.Top);
        _footer.Margin = new Thickness(PanelLayout.Padding, -PanelLayout.Padding, PanelLayout.Padding, PanelLayout.Padding);
        _footer.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(_footer, Dock.Bottom);
        var layout = new DockPanel();
        layout.Children.Add(_top);
        layout.Children.Add(_footer);
        layout.Children.Add(scrollArea);
        var frame = new Grid();
        frame.Children.Add(layout);
        frame.Children.Add(MakeMoveGrip()); // 위 여백에 겹쳐 놓아 다른 화면 배치는 그대로 둔다
        Shell.Child = frame;

        SizeChanged += (s, e) => Place();
        Deactivated += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(CloseIfLeft));
        KeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape && Ui.Busy == 0) { if (_atHome) Close(); else GoBack(); } // 파일을 옮기는 중에는 닫지 않는다
        };
        Closed += (s, e) =>
        {
            _closed = true;
            _lastClosedAt = DateTime.Now;
            StopWatching();
            StopSearch();
            App.DrivesChanged -= OnDrivesChanged;
            _toastTimer?.Stop();
            _leftTimer?.Stop();
            if (_current == this) _current = null;
            Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(App.TrimMemory));
        };
        DragOver += OnDragOver;
        DragLeave += (s, e) => HideDropMarks(); // 아이콘 사이를 지날 때도 올라오므로 놓을 자리는 지우지 않는다
        Drop += OnDrop;
        MouseRightButtonUp += (s, e) =>
        {
            if (_open is not { } g) return;
            var menu = new List<Mi>();
            if (g.IsFolder && Directory.Exists(g.FolderPath)) menu.Add(Mi.Of("폴더 추가", () => AddFolder(g)));
            menu.Add(Mi.Of("사이트 추가", () => AddSite(g)));
            PopupMenu.ShowAt(MouseDip(), menu);
        };

        App.DrivesChanged += OnDrivesChanged;
        ShowHome();
        App.RefreshDrives();
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(ConvertListGroupsIfAny));
    }

    /// <summary>내용이 넘칠 때만 오른쪽에 나타나는 스크롤 막대. 끌거나 빈 곳을 눌러 움직인다.</summary>
    ScrollBar MakeScrollBar()
    {
        var bar = new ScrollBar
        {
            Orientation = Orientation.Vertical, Width = 11, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 2, PanelLayout.Padding), Visibility = Visibility.Collapsed,
            Template = Ui.ScrollBarTemplate(),
        };
        _scroll.ScrollChanged += (s, e) =>
        {
            bar.Visibility = _scroll.ScrollableHeight > 1 ? Visibility.Visible : Visibility.Collapsed; // 화면 배율로 생기는 1 미만의 차이는 넘친 것이 아니다
            bar.Maximum = _scroll.ScrollableHeight;
            bar.ViewportSize = _scroll.ViewportHeight;
            bar.LargeChange = _rowStep > 0 ? _rowStep : _scroll.ViewportHeight;
            bar.SmallChange = _rowStep > 0 ? _rowStep : 16;
            if (Mouse.Captured is not Thumb) bar.Value = _scroll.VerticalOffset; // 끄는 동안에는 막대가 마우스를 부드럽게 따라간다
        };
        bar.Scroll += (s, e) =>
        {
            _scroll.ScrollToVerticalOffset(PanelLayout.SnapToRow(e.NewValue, _rowStep, _scroll.ScrollableHeight)); // 행이 잘려 보이지 않게
            if (e.ScrollEventType == ScrollEventType.EndScroll) bar.Value = _scroll.VerticalOffset;
        };
        return bar;
    }

    /// <summary>
    /// 패널에서 포커스가 떠난 동안 지켜본다. 다른 프로그램이나 바탕화면으로 가면 닫고,
    /// 파일 탐색기에 있거나 마우스 버튼을 누르고 있는 동안(파일을 끌어오는 중일 수 있음)은 열어 둔다.
    /// </summary>
    void CloseIfLeft()
    {
        _leftTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (s, e) => CheckLeft(), Dispatcher);
        _leftTimer.Start();
        CheckLeft();
    }

    void CheckLeft()
    {
        if (!IsVisible || IsActive)
        {
            _busyWhileAway = false;
            _leftTimer.Stop();
            return;
        }
        if (Ui.Busy != 0) { _busyWhileAway = true; return; }
        if (Native.LeftButtonDown()) { _buttonDownAt = DateTime.Now; return; }
        if ((DateTime.Now - _buttonDownAt).TotalMilliseconds < 150) return; // 버튼을 뗀 뒤 놓기 처리가 도착할 시간을 준다
        if ((DateTime.Now - _droppedAt).TotalMilliseconds < 500) return;
        var foreground = Native.ForegroundClass();
        if (_busyWhileAway)
        {
            _busyWhileAway = false;
            // 바탕화면에 끌어다 놓고 묻는 창을 닫으면 앞에 바탕화면이 남는다. 실행 취소 알림이 사라지지 않게 패널로 돌아온다
            if (_toast != null && FocusRule.IsDesktop(foreground))
            {
                Native.BringToFront(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                return;
            }
        }
        if (FocusRule.StaysOpenOver(foreground, FocusRule.IsDesktop(foreground) ? Native.DesktopSelectedCount() : 0)) return;
        _leftTimer.Stop();
        Close();
    }

    /// <summary>화면을 옮겨 다닐 때도 창 폭이 확실히 바뀌도록 최소·최대 폭까지 함께 맞춘다.</summary>
    void SetWidth(double width)
    {
        MinWidth = 0;
        MaxWidth = double.PositiveInfinity;
        Width = width;
        MinWidth = width;
        MaxWidth = width;
    }

    void Place()
    {
        var area = SystemParameters.WorkArea;
        double bottom = area.Bottom;
        if (Native.TaskbarRect() is { } tb && tb.Top > 0) bottom = Math.Min(bottom, tb.Top * Native.PixelToDip);
        Left = PanelLayout.ClampLeft(_anchorX - ActualWidth / 2, ActualWidth, area.Left, area.Right);
        Top = Math.Max(area.Top + 12, bottom - 12 - ActualHeight);
    }

    /// <summary>창 위 가운데의 작은 손잡이. 잡고 좌우로 끌면 창이 따라 움직인다(위아래는 그대로).</summary>
    FrameworkElement MakeMoveGrip()
    {
        var pill = new Border
        {
            Width = 36, Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.Faint,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        var grip = new Border
        {
            Width = 72, Height = PanelLayout.Padding - 2, Background = Brushes.Transparent, Child = pill,
            VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center,
            Cursor = Cursors.SizeWE, ToolTip = "좌우로 끌어 창 옮기기",
        };
        double startX = 0;
        grip.MouseEnter += (s, e) => pill.Background = Ui.SubText;
        grip.MouseLeave += (s, e) => { if (!grip.IsMouseCaptured) pill.Background = Ui.Faint; };
        grip.MouseLeftButtonDown += (s, e) =>
        {
            startX = e.GetPosition(this).X;
            grip.CaptureMouse();
            e.Handled = true;
        };
        grip.MouseMove += (s, e) =>
        {
            if (!grip.IsMouseCaptured) return;
            // 창이 마우스를 따라 움직이므로 창 안에서의 위치가 처음과 같아지게 옮긴다
            var area = SystemParameters.WorkArea;
            Left = PanelLayout.ClampLeft(Left + e.GetPosition(this).X - startX, ActualWidth, area.Left, area.Right);
            _anchorX = Left + ActualWidth / 2; // 화면이 바뀌어 창 크기가 달라져도 옮긴 자리를 기준으로 둔다
        };
        grip.MouseLeftButtonUp += (s, e) =>
        {
            if (!grip.IsMouseCaptured) return;
            grip.ReleaseMouseCapture();
            e.Handled = true;
            RememberPlace();
        };
        grip.LostMouseCapture += (s, e) =>
        {
            if (!grip.IsMouseOver) pill.Background = Ui.Faint;
            RememberPlace(); // Alt+Tab 등으로 끌기가 끊겨도 옮긴 자리를 남긴다 (같은 자리면 저장하지 않음)
        };
        return grip;
    }

    /// <summary>창을 지금 화면의 가운데로 옮기고 그 자리를 기억한다.</summary>
    void CenterOnScreen()
    {
        var area = SystemParameters.WorkArea;
        _anchorX = area.Left + area.Width / 2;
        Left = PanelLayout.ClampLeft(_anchorX - ActualWidth / 2, ActualWidth, area.Left, area.Right);
        RememberPlace();
    }

    /// <summary>다음에 열 때도 이 자리에 열리도록 창 가운데 X를 설정에 저장한다.</summary>
    void RememberPlace()
    {
        if (Cfg.PanelCenterX is { } old && Math.Abs(old - _anchorX) < 0.5) return;
        Cfg.PanelCenterX = _anchorX;
        App.Save();
    }

    // ───────── 그룹 목록 화면 ─────────
    public void ShowHome()
    {
        _expandedGroup = null;
        _pending = null;
        HideToast();
        ClearView(atHome: true);

        var header = new DockPanel { Height = 24, Margin = new Thickness(0, 0, 0, PanelLayout.Padding) };
        var gear = Ui.Button(Ui.Glyph(Ui.GlyphGear, 18, 1.1), 36, 36, 10, ShowSettings, "설정");
        gear.Margin = new Thickness(0, -6, -9, -6); // 아이콘이 오른쪽 상자 끝과 나란하게
        DockPanel.SetDock(gear, Dock.Right);
        header.Children.Add(gear);
        var search = Ui.Button(Ui.Glyph(Ui.GlyphSearch, 18, 1.4), 36, 36, 10, ShowSearch, "파일 검색");
        search.Margin = new Thickness(0, -6, 0, -6);
        DockPanel.SetDock(search, Dock.Right);
        header.Children.Add(search);
        var plus =Ui.Button(Ui.Glyph(Ui.GlyphPlus, 18, 1.4), 36, 36, 10, StartNewGroup, "새 그룹");
        plus.Margin = new Thickness(0, -6, 0, -6);
        DockPanel.SetDock(plus, Dock.Right);
        header.Children.Add(plus);
        if (App.Drives.Count > 0)
        {
            var usb = DriveButton();
            DockPanel.SetDock(usb, Dock.Right);
            header.Children.Add(usb);
        }
        header.Children.Add(Ui.TitleButton(Ui.Label("GroupBy", 16, Ui.Text, FontWeights.Medium), CenterOnScreen, "화면 가운데로", Cursors.Hand));
        _top.Children.Add(header);

        var driveTiles = ExternalDrives.GroupsFor(Cfg, App.Drives);
        int tileCount = Cfg.Groups.Count + driveTiles.Count;
        if (tileCount == 0)
        {
            var none = Ui.Label("그룹이 없습니다. 새 그룹을 만들거나 폴더를 여기로 끌어다 놓으십시오.", 12, Ui.SubText);
            none.TextWrapping = TextWrapping.Wrap;
            none.TextTrimming = TextTrimming.None;
            none.Margin = new Thickness(0, 8, 0, 8);
            SetWidth(EmptyWidth);
            _root.Children.Add(none);
            return;
        }
        var area = SystemParameters.WorkArea.Width;
        int cols = Cfg.GroupColumnsFor(tileCount, PanelLayout.MaxGroupColumns(area));
        SetWidth(Math.Max(NarrowestWidth, PanelLayout.GroupWidth(cols)));
        _scroll.MaxHeight = PanelLayout.GroupViewport(Cfg.GroupGrid.Rows, _scroll.MaxHeight);
        _rowStep = L.TileHeight + L.Gap;
        var grid = new WrapPanel { Width = cols * (L.BoxSize + L.Gap), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, -L.Gap, -L.Gap) };
        foreach (var g in Cfg.Groups.Concat(driveTiles)) grid.Children.Add(GroupTile(g));
        _groupGrid = grid;

        _root.Children.Add(grid);
    }

    FrameworkElement GroupTile(Group g)
    {
        var pg = Cfg.PreviewOf(g);
        var (miniIcon, miniGap, _) = PanelLayout.PreviewSpacing(pg);
        var minis = new UniformGrid
        {
            Columns = pg.Columns, Rows = pg.Rows,
            Width = pg.Columns * (miniIcon + miniGap), Height = pg.Rows * (miniIcon + miniGap),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        foreach (var it in ItemsOf(g).Take(pg.Columns * pg.Rows))
            minis.Children.Add(new Border { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Child = Icons.Element(it, miniIcon) });

        var label = Ui.Label(g.Name, 12, Ui.Text);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new Thickness(-6, 8, -6, 0);
        label.MaxWidth = L.BoxSize + L.Gap;

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (Icons.Cover(g.CoverImage) is { } cover)
        {
            var brush = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
            if (Covers.IsGif(g.CoverImage)) GifCover.Play(g.CoverImage, brush);
            stack.Children.Add(new Border { Width = L.BoxSize, Height = L.BoxSize, CornerRadius = new CornerRadius(Ui.S.TileRadius), Background = brush });
        }
        else stack.Children.Add(Ui.TileBox(L.BoxSize, L.BoxSize, Ui.S.TileRadius, minis));
        stack.Children.Add(label);
        // 탐색기에서 폴더를 지우거나 옮기면 칸을 흐리게 한다. 휴지통에서 복원하면 다시 열 때 원래대로 보인다
        bool missing = g.IsFolder && !g.IsDrive && !Directory.Exists(g.FolderPath);
        if (missing) stack.Opacity = MissingOpacity;

        // 끄는 동안 칸이 있던 자리는 점선 빈자리로 보인다
        var slot = new System.Windows.Shapes.Rectangle
        {
            Width = L.BoxSize, Height = L.BoxSize, RadiusX = Ui.S.TileRadius, RadiusY = Ui.S.TileRadius,
            Stroke = Ui.SubText, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 },
            VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden,
        };
        var body = new Grid();
        body.Children.Add(stack);
        body.Children.Add(slot);

        var tile = Ui.Button(body, L.BoxSize, L.TileHeight, 0, null, missing ? "폴더를 찾을 수 없습니다.\n" + g.FolderPath : g.IsFolder ? g.FolderPath : null);
        Ui.OnDoubleClick(tile, () => ShowGroup(g));
        tile.Margin = new Thickness(0, 0, L.Gap, L.Gap);
        tile.MouseRightButtonUp += (s, e) =>
        {
            e.Handled = true;
            if (!g.IsDrive) { PopupMenu.ShowAt(MouseDip(), GroupMenu(g)); return; }
            if (App.Drives.FirstOrDefault(d => d.Id == g.DriveId) is { } drive) PopupMenu.ShowAt(MouseDip(), DriveMenu(drive));
            else ShowHome(); // 이미 연결이 해제된 칸
        };

        // 칸을 끌면 다른 칸들이 비켜나 빈자리가 생기고, 놓으면 그 자리로 들어간다
        Point? down = null;
        tile.PreviewMouseLeftButtonDown += (s, e) => down = e.GetPosition(tile);
        tile.PreviewMouseLeftButtonUp += (s, e) => down = null;
        tile.PreviewMouseMove += (s, e) =>
        {
            if (g.IsDrive || down is not { } d || e.LeftButton != MouseButtonState.Pressed) return; // 저장소 칸은 순서를 바꾸거나 끌어내지 않는다
            var p = e.GetPosition(tile);
            if (Math.Abs(p.X - d.X) < 6 && Math.Abs(p.Y - d.Y) < 6) return;
            down = null;
            StartGroupDrag(tile, stack, slot, g);
        };

        // 그룹을 열지 않고 칸 위에 바로 끌어다 놓을 수 있다
        tile.AllowDrop = true;
        void Accept(object s, DragEventArgs e)
        {
            e.Handled = true;
            if (e.Data.GetDataPresent(DragFormat)) // 아이콘을 끄는 중에 화면이 바뀌어도 다른 그룹으로 옮기지 않는다
            {
                e.Effects = DragDropEffects.None;
                return;
            }
            if (e.Data.GetDataPresent(GroupDragFormat))
            {
                e.Effects = DragDropEffects.Copy;
                GroupDragOver(tile, g); // 순서 바꾸기는 칸을 밝히지 않는다 (밝아지면 안에 넣는 것처럼 보인다)
                return;
            }
            tile.Background = Ui.Hover;
            e.Effects = DragDropEffects.Copy;
        }
        tile.DragEnter += Accept;
        tile.DragOver += Accept;
        tile.DragLeave += (s, e) => tile.Background = Brushes.Transparent;
        tile.Drop += (s, e) =>
        {
            e.Handled = true;
            tile.Background = Brushes.Transparent;
            NoteDrop();
            if (e.Data.GetDataPresent(DragFormat)) return;
            if (e.Data.GetDataPresent(GroupDragFormat)) { CommitGroupDrag(); return; }
            DropOnTile(g, e.Data);
        };
        return tile;
    }


    void DropOnTile(Group g, IDataObject data)
    {
        if (IsMoving(g)) return;
        if (g.IsFolder)
        {
            ShowGroup(g); // 옮길지 복사할지 그 폴더 화면에서 묻는다
            DropOnFolder(g, data);
            return;
        }
        var items = Launcher.FromDrop(data);
        if (items.Count == 0) return;
        g.Items.AddRange(items);
        App.Save();
        ShowHome();
        var what = items.Count == 1 ? items[0].Name : $"{items.Count}개 항목";
        ShowToast($"{what}을(를) '{g.Name}'에 추가했습니다.", null, null);
    }

    /// <summary>방금 놓았으니 패널을 앞으로 가져오고 닫지 않는다.</summary>
    void NoteDrop()
    {
        _droppedAt = DateTime.Now;
        Native.BringToFront(new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }

    // ───────── 그룹 안 화면 ─────────
    public void ShowGroup(Group g)
    {
        if (_closed) return; // 옮기기가 끝나기 전에 창이 닫혔을 때 (폴더 감시를 다시 시작하지 않게)
        ClearView(atHome: false, open: g);
        if (g.IsFolder) { ShowFolder(g); return; }

        _top.Children.Add(Header(g.Name, ShowHome, "그룹 목록", () => Rename(g)));
        var items = g.Items.ToList();
        SizeForItems(items.Count);
        if (items.Count == 0)
        {
            var empty = Ui.Label("파일이나 사이트를 여기로 끌어다 놓으십시오.", 12, Ui.SubText);
            empty.TextWrapping = TextWrapping.Wrap;
            empty.TextTrimming = TextTrimming.None;
            empty.TextAlignment = TextAlignment.Center;
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Margin = new Thickness(0, 24, 0, 24);
            _root.Children.Add(empty);
            return;
        }
        _root.Children.Add(ItemGrid(g, items));
    }

    /// <summary>항목 배열에 맞춰 창 폭과 보이는 행 수를 정한다.</summary>
    void SizeForItems(int count)
    {
        _itemWidth = L.ItemWidth;
        _itemHeight = L.ItemHeight;
        _rowStep = L.ItemHeight;
        if (Expanded)
        {
            // 크게 보기: 아이콘 수와 상관없이 화면의 3/4 크기로 열고, 이름이 잘리지 않게 칸을 키운다
            var area = SystemParameters.WorkArea;
            var chrome = ExpandedChromeHeight + (_pending != null ? ExpandedCardHeight : 0);
            var (columns, rows) = PanelLayout.ExpandedGrid(area.Width, area.Height, chrome);
            _itemColumns = columns;
            _itemWidth = PanelLayout.ExpandedItemWidth;
            _itemHeight = _rowStep = PanelLayout.ExpandedItemHeight;
            SetWidth(Math.Max(NarrowestWidth, PanelLayout.ExpandedWidth(columns)));
            _scroll.MinHeight = _scroll.MaxHeight = rows * _itemHeight; // 아이콘이 적어도 같은 크기로 연다
            return;
        }
        _itemColumns = Cfg.ItemColumnsFor(count, PanelLayout.MaxItemColumns(SystemParameters.WorkArea.Width));
        SetWidth(Math.Max(NarrowestWidth, PanelLayout.ItemsWidth(_itemColumns)));
        _scroll.MaxHeight = PanelLayout.ItemsViewport(Cfg.ItemGrid.Rows, _scroll.MaxHeight);
    }

    FrameworkElement ItemGrid(Group g, List<Item> items)
    {
        var wrap = new WrapPanel { Width = _itemWidth * _itemColumns, HorizontalAlignment = HorizontalAlignment.Left };
        _itemGrid = wrap;
        for (int i = 0; i < items.Count; i++) wrap.Children.Add(ItemTile(g, items[i], i));
        // 끄는 동안 놓을 자리를 아이콘 위에 겹쳐 보여 준다 (마우스는 아래 아이콘이 받는다)
        _dropLayer = new Canvas { IsHitTestVisible = false };
        var host = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-PanelLayout.ItemOverhang, 0, -PanelLayout.ItemOverhang, 0) };
        host.Children.Add(wrap);
        host.Children.Add(_dropLayer);
        return host;
    }

    FrameworkElement ItemTile(Group g, Item it, int index)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var icon = Icons.Element(it, L.ItemIcon);
        icon.Margin = new Thickness(0, 0, 0, 6);
        stack.Children.Add(icon);
        var name = Ui.Label(it.Name, 12, Ui.Text);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.MaxWidth = _itemWidth - 6;
        if (Expanded) // 크게 보기는 이름을 세 줄까지 보여 준다. 이름 길이와 상관없이 아이콘 줄이 맞도록 위에 붙인다
        {
            stack.VerticalAlignment = VerticalAlignment.Top;
            stack.Margin = new Thickness(0, PanelLayout.ExpandedTopPad, 0, 0);
            name.TextWrapping = TextWrapping.Wrap;
            name.TextAlignment = TextAlignment.Center;
            name.LineHeight = 16;
            name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            name.MaxHeight = name.LineHeight * PanelLayout.ExpandedNameLines;
        }
        stack.Children.Add(name);

        // 끄는 동안 아이콘이 있던 자리는 그룹 칸처럼 점선 빈자리로 보인다
        var slot = new System.Windows.Shapes.Rectangle
        {
            Margin = new Thickness(6), RadiusX = 12, RadiusY = 12,
            Stroke = Ui.SubText, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 },
            Visibility = Visibility.Hidden,
        };
        var body = new Grid();
        body.Children.Add(stack);
        body.Children.Add(slot);

        bool exists = Launcher.Exists(it);
        var tile = Ui.Button(body, _itemWidth, _itemHeight, 12, null, exists ? it.Target : "원본을 찾을 수 없습니다.");
        Ui.OnDoubleClick(tile, () => Open(g, it));
        if (!exists) tile.Opacity = 0.5;
        tile.MouseRightButtonUp += (s, e) => { e.Handled = true; PopupMenu.ShowAt(MouseDip(), ItemMenu(g, it)); };

        Point? down = null;
        tile.PreviewMouseLeftButtonDown += (s, e) => down = e.GetPosition(tile);
        tile.PreviewMouseLeftButtonUp += (s, e) => down = null;
        tile.PreviewMouseMove += (s, e) =>
        {
            if (down is not { } d || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(tile);
            if (Math.Abs(p.X - d.X) < 6 && Math.Abs(p.Y - d.Y) < 6) return;
            down = null;
            StartDragOut(tile, stack, slot, g, it, index);
        };

        if (!g.IsFolder)
        {
            tile.AllowDrop = true;
            tile.Drop += (s, e) =>
            {
                if (!e.Data.GetDataPresent(DragFormat)) return;
                e.Handled = true;
                MoveItem(g, (int)e.Data.GetData(DragFormat), index);
            };
        }
        else
        {
            // 폴더 아이콘 위에 놓으면 그 폴더 안으로 넣는다("'이름'에 넣기"가 보인다). 패널 안에서 끈 아이콘은 가운데에 놓을 때만 넣고,
            // 가장자리는 순서를 바꾼다(세로 막대가 보인다). 그 밖에 밖에서 끌어온 파일은 패널이 지금 폴더로 받는다
            tile.AllowDrop = true;
            bool reorderable = !g.IsDrive && !g.IsInner;
            bool isFolder = it.Kind == "folder" && exists;
            bool IsSelf() => string.Equals(_dragOutPath, it.Target, StringComparison.OrdinalIgnoreCase);
            bool IntoFolder(DragEventArgs e)
            {
                if (!isFolder || IsSelf()) return false;
                if (!reorderable || !e.Data.GetDataPresent(InsideFormat)) return true;
                return PanelLayout.IsDropCenter(e.GetPosition(tile).X, tile.ActualWidth);
            }
            void Over(object s, DragEventArgs e)
            {
                if (IntoFolder(e))
                {
                    e.Handled = true;
                    e.Effects = DragDropEffects.Copy;
                    tile.Background = Ui.Hover;
                    ShowIntoFolder(tile, it);
                    return;
                }
                if (isFolder) tile.Background = Brushes.Transparent;
                if (!reorderable || !e.Data.GetDataPresent(DragFormat)) { ClearDropMarks(); return; } // 패널이 지금 폴더로 받는다
                e.Handled = true;
                e.Effects = DragDropEffects.Copy;
                if (PathOf(it) == _dragItemPath) ClearDropMarks(); // 제자리
                else ShowInsertBar(tile, it, e.GetPosition(tile).X);
            }
            tile.DragEnter += Over;
            tile.DragOver += Over;
            tile.DragLeave += (s, e) =>
            {
                if (isFolder) tile.Background = Brushes.Transparent;
                HideDropMarks(); // 다른 아이콘으로 넘어가면 그 아이콘이 다시 보여 준다. 놓을 자리는 빈 곳에 갈 때만 지운다
            };
            tile.Drop += (s, e) =>
            {
                if (isFolder) tile.Background = Brushes.Transparent;
                if (IntoFolder(e))
                {
                    e.Handled = true;
                    ClearDropMarks();
                    NoteDrop();
                    if (e.Data.GetDataPresent(InsideFormat)) _dropIntoFolder = it.Target; // 끌기가 끝난 뒤 옮긴다
                    else DropOnFolder(g.Inner(it.Target), e.Data, view: g);
                    return;
                }
                if (!reorderable || !e.Data.GetDataPresent(DragFormat)) return;
                e.Handled = true;
                HideDropMarks(); // 놓을 자리는 끌기가 끝날 때 저장한다
                _itemOrderDropped = true;
            };
        }
        return tile;
    }

    /// <summary>
    /// 항목을 끌기 시작한다. 패널 안에 놓으면 순서 바꾸기다.
    /// 탐색기·바탕화면에 놓으면 탐색기가 처리하기 전에 가로채서 이동·복사·취소를 묻는다.
    /// 그 밖의 프로그램(메일 등)에 놓으면 그 프로그램이 복사해 간다.
    /// </summary>
    void StartDragOut(Border tile, FrameworkElement stack, FrameworkElement slot, Group g, Item it, int index)
    {
        if (Ui.Busy != 0) return; // 파일을 옮기는 중에는 끝난 뒤 화면이 다시 그려지므로 끌지 않는다
        var data = new DataObject();
        bool reorder = g.IsFolder && !g.IsDrive && !g.IsInner; // 저장소 칸과 안쪽 폴더는 순서를 기억하지 않는다
        if (!g.IsFolder || reorder) data.SetData(DragFormat, index);
        var path = DragOutPath(it);
        if (path != null)
        {
            if (g.IsFolder) data.SetData(InsideFormat, path); // 이 패널의 폴더 아이콘에 놓으면 그 안으로 옮긴다
            data.SetData(DataFormats.FileDrop, new[] { path });
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(1))); // 1 = 복사
        }
        else if (g.IsFolder) return; // 끌어낼 파일이 없음

        IntPtr droppedOn = IntPtr.Zero;
        string droppedClass = null;
        (int X, int Y) droppedAt = default; // 놓은 순간의 위치 (묻기 전에 마우스가 움직여도 그대로)
        void OnQuery(object s, QueryContinueDragEventArgs e)
        {
            if (e.EscapePressed || (e.KeyStates & DragDropKeyStates.LeftMouseButton) != 0) return;
            var (window, cls) = Native.WindowAtCursor();
            if (path == null || !FocusRule.AsksOnDropOver(cls)) return;
            droppedOn = window;
            droppedClass = cls;
            droppedAt = Native.CursorPos();
            e.Action = DragAction.Cancel;
            e.Handled = true;
        }
        var ghost = reorder ? GhostOf(stack) : null;
        if (reorder)
        {
            ghost.IsOpen = true;
            MoveGhost(ghost);
            BeginItemDrag(tile, stack, slot, g, it);
        }
        GiveFeedbackEventHandler follow = (s, e) =>
        {
            if (ghost != null) MoveGhost(ghost);
            DragAutoScroll();
        };
        tile.GiveFeedback += follow;
        tile.QueryContinueDrag += OnQuery;
        _dragOutPath = path;
        _dropIntoFolder = null;
        try { DragDrop.DoDragDrop(tile, data, DragDropEffects.Copy); } // 다른 프로그램이 원본을 옮겨 가지 못하게 복사만 허락한다
        finally
        {
            tile.GiveFeedback -= follow;
            tile.QueryContinueDrag -= OnQuery;
            if (ghost != null) ghost.IsOpen = false;
            _dragOutPath = null;
            if (_dropIntoFolder != null) _itemOrderDropped = false; // 폴더에 넣었으면 끄는 동안 바뀐 순서는 저장하지 않는다
            if (reorder) EndItemDrag(g);
        }
        if (_dropIntoFolder is { } folder)
        {
            _dropIntoFolder = null;
            MoveIntoFolder(g, it, folder);
            return;
        }
        if (droppedOn != IntPtr.Zero) AskDragOut(g, it, path, droppedOn, droppedClass, droppedAt.X, droppedAt.Y);
    }

    /// <summary>끌어낼 파일 경로. 사이트와 프로그램은 임시 폴더에 .url·바로가기를 만들어 건넨다. 원본이 없으면 null.</summary>
    static string DragOutPath(Item it)
    {
        if (!Launcher.Exists(it)) return null;
        if (it.SourceFile != null) return it.SourceFile; // 폴더 그룹의 .url 파일은 그 파일을 건넨다
        var kind = DragOut.Classify(it);
        if (kind == DragOutKind.AsIs) return it.Target;
        try
        {
            Directory.CreateDirectory(App.DragTempDir);
            if (kind == DragOutKind.UrlFile) return Exporter.WriteUrlFile(it, App.DragTempDir);
            var lnk = Path.Combine(App.DragTempDir, FolderOps.UniqueName(App.DragTempDir, Exporter.SafeName(it.Name) + ".lnk"));
            return Launcher.CreateShortcut(lnk, it.Target) ? lnk : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log("끌어내기 준비 실패: " + e.Message);
            return null;
        }
    }

    void Open(Group g, Item it)
    {
        if (!Launcher.Exists(it))
        {
            if (g.IsFolder) Dlg.Info($"'{it.Name}'을(를) 찾을 수 없습니다. 이동되었거나 삭제되었습니다.");
            else if (Dlg.Confirm("원본 없음", $"'{it.Name}'의 원본이 이동되었거나 삭제되었습니다.\n다시 연결하시겠습니까?", "다시 연결")) Reconnect(g, it);
            return;
        }
        if (g.IsFolder && it.Kind == "folder") { OpenInner(g, it); return; }
        Close();
        Launcher.Launch(it);
    }

    void Reconnect(Group g, Item it)
    {
        string path = null;
        if (it.Kind == "folder") path = PickFolder(it.Name + " 폴더 다시 연결");
        else
        {
            var d = new OpenFileDialog { Title = it.Name + " 다시 연결" };
            if (Ui.Modal(d) == true) path = d.FileName;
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
        if (Ui.Busy != 0) { Dlg.Info("파일 작업이 끝난 뒤 다시 시도하십시오."); return; } // 옮기는 중에 폴더 이름이 바뀌면 파일이 그룹 밖에 남는다
        var n = Dlg.Input("그룹 이름", g.Name)?.Trim();
        if (string.IsNullOrEmpty(n) || n == g.Name || Ui.Busy != 0 || IsMoving(g)) return;
        g.Name = n;
        var note = RenameGroupFolder(g, n);
        App.Save();
        if (_open == g) ShowGroup(g); else ShowHome();
        if (note != null) Dlg.Info(note);
    }

    /// <summary>폴더 이름도 그룹 이름에 맞춘다. GroupBy가 만든 저장소 안의 폴더만 바로 바꾸고, 그 밖의 폴더는 묻는다. 알릴 내용이 있으면 돌려준다.</summary>
    string RenameGroupFolder(Group g, string name)
    {
        if (!g.IsFolder || !Directory.Exists(g.FolderPath)) return null;
        var policy = Storage.RenamePolicy(Cfg, g, Launcher.IsProtectedFolder(g.FolderPath));
        if (policy == FolderRename.Keep)
            return "이 폴더는 보호된 폴더이거나 안에 저장소나 다른 그룹이 있어 폴더 이름을 유지합니다. 그룹 이름만 변경했습니다.";
        if (policy == FolderRename.Ask && !Dlg.Confirm("폴더 이름 변경", $"이 폴더는 GroupBy가 만든 폴더가 아닐 수 있습니다. 폴더 이름도 변경하시겠습니까?\n{g.FolderPath}", "변경")) return null;

        StopWatching();
        var old = g.FolderPath;
        var r = FolderOps.RenameFolder(old, name);
        if (!r.Ok) return $"폴더 이름을 변경할 수 없습니다. 그룹 이름만 변경했습니다.\n{r.Error}";
        g.FolderPath = r.Dest;
        if (policy == FolderRename.Automatic) g.OwnedFolder = r.Dest;
        App.Undo.RenameFolder(old, r.Dest);        var folderName = Path.GetFileName(r.Dest);
        return folderName == name ? null : $"폴더 이름은 '{folderName}'(으)로 변경했습니다.";
    }

    // ───────── 설정 화면 ─────────
    void ShowSettings()
    {
        HideToast();
        ClearView(atHome: false);
        _top.Children.Add(Header("설정", ShowHome, "그룹 목록"));

        SettingRow("그룹 배열", Cfg.GroupGrid.ToString(), () => ChooseGrid("그룹 배열", Cfg.GroupGrid, g => Cfg.GroupGrid = g));
        if (Cfg.GroupGrid.IsSingleRow)
            SettingRow("한 줄 최대 그룹 수", Cfg.GroupSingleRowMax > 0 ? $"{Cfg.GroupSingleRowMax}개" : "화면에 맞게",
                () => ChooseSingleRowMax("그룹", Cfg.GroupSingleRowMax, n => Cfg.GroupSingleRowMax = n));
        SettingRow("아이콘 배열",Cfg.PreviewGrid.ToString(), () => ChooseGrid("아이콘 배열", Cfg.PreviewGrid, g => Cfg.PreviewGrid = g,
            new[] { new GridSize(2, 2), new GridSize(3, 3), new GridSize(4, 4) }, GridSize.MaxPreview));
        SettingRow("그룹을 열었을 때 아이콘 배열", Cfg.ItemGrid.ToString(), () => ChooseGrid("그룹을 열었을 때 아이콘 배열", Cfg.ItemGrid, g => Cfg.ItemGrid = g));
        if (Cfg.ItemGrid.IsSingleRow)
            SettingRow("한 줄 최대 아이콘 수", Cfg.ItemSingleRowMax > 0 ? $"{Cfg.ItemSingleRowMax}개" : "화면에 맞게",
                () => ChooseSingleRowMax("아이콘", Cfg.ItemSingleRowMax, n => Cfg.ItemSingleRowMax = n));
        SettingRow("저장소", Cfg.StoragePath.Length > 0 ? FolderOps.Trail(Cfg.StoragePath) : "없음", () => { if (PickStorage() != null) ShowSettings(); });
        var recent = App.Undo.Entries.Take(10).ToList();
        SettingRow("최근 이동 실행 취소", recent.Count == 0 ? "없음" : $"{recent.Count}건", () =>
        {
            if (recent.Count == 0) return;
            PopupMenu.ShowAt(MouseDip(), recent.Select(e => Mi.Of(Path.GetFileName(e.To),
                () => UndoMoves(new List<UndoEntry> { e }, () => { if (_open == null && !_atHome) ShowSettings(); }),
                note: e.Created ? "내보낸 파일을 휴지통으로 이동합니다." : "원래 위치: " + FolderOps.Trail(Path.GetDirectoryName(e.From) ?? ""))).ToList());
        });
        _root.Children.Add(new Border { Height = 1, Background = Ui.Border, Margin = new Thickness(0, 4, 0, 4) });
        SettingRow("GroupBy 종료", null, () => Application.Current.Shutdown());
    }

    // ───────── 메뉴 ─────────
    List<Mi> ItemMenu(Group g, Item it)
    {
        var menu = new List<Mi>
        {
            Mi.Of("열기", () => Open(g, it)),
            Mi.Of(g.IsFolder && it.Kind == "folder" ? "탐색기에서 열기" : "파일 위치 열기", () => Launcher.OpenLocation(it), enabled: it.Kind != "url" || it.SourceFile != null),
        };
        if (g.IsFolder)
        {
            if (it.Kind == "url") menu.Add(Mi.Of("작업 표시줄에 고정...", () => MakePinLink(it), note: "고정용 바로 가기를 만듭니다."));
            menu.Add(MoveToFolderMenu(g, it));
            if (it.Kind == "folder") menu.Add(Mi.Of("그룹으로 추가", () => AddAsGroup(g, it), note: "폴더는 그대로 두고 그룹 목록에 추가합니다."));
            menu.Add(Mi.Of("폴더 추가", () => AddFolder(g))); // 아이콘으로 꽉 찬 그룹에서도 쓸 수 있게
            menu.Add(Mi.Line());
            bool external = ExternalDrives.IsOnExternal(it.SourceFile ?? it.Target, App.Drives);
            menu.Add(Mi.Of("파일 삭제", () => DeleteFile(g, it), note: external ? "복원하지 못할 수 있습니다." : "휴지통으로 이동합니다."));
            return menu;
        }

        if (it.Kind == "url")
        {
            menu.Add(Mi.Of("작업 표시줄에 고정...", () => MakePinLink(it), note: "고정용 바로 가기를 만듭니다."));
        }
        menu.Add(Mi.Of("이름 변경", () =>
        {
            var n = Dlg.Input("이름 변경", it.Name);
            if (n == null) return;
            it.Name = n;
            App.Save();
            ShowGroup(g);
        }));
        var others = Cfg.Groups.Where(x => x != g && !x.IsFolder).ToList();
        if (others.Count > 0)
            menu.Add(Mi.Group("다른 그룹으로 이동", others.Select(o => Mi.Of(o.Name, () =>
            {
                g.Items.Remove(it);
                o.Items.Add(it);
                App.Save();
                ShowGroup(g);
            })).ToList()));
        menu.Add(Mi.Line());
        menu.Add(Mi.Of("그룹에서 제거", () =>
        {
            g.Items.Remove(it);
            App.Save();
            ShowGroup(g);
        }, note: "원본 파일은 삭제되지 않습니다."));
        // 목록 그룹에서는 파일·폴더만 지울 수 있다 (프로그램 본체는 지우지 않는다)
        if (it.Kind is "file" or "folder" && Launcher.Exists(it))
            menu.Add(Mi.Of("파일 삭제", () => DeleteFile(g, it), note: ExternalDrives.IsOnExternal(it.Target, App.Drives) ? "복원하지 못할 수 있습니다." : "원본을 휴지통으로 이동합니다."));
        return menu;
    }

    /// <summary>항목의 원본을 휴지통으로 보낸다. 항상 먼저 묻는다.</summary>
    void DeleteFile(Group g, Item it)
    {
        var target = it.SourceFile ?? it.Target;
        bool isDir = Directory.Exists(target);
        if (isDir && Launcher.IsProtectedFolder(target))
        {
            Dlg.Info($"'{it.Name}'은(는) 보호된 폴더이므로 삭제할 수 없습니다.");
            return;
        }
        if (isDir && GroupOut.HoldsGroups(Cfg, target))
        {
            Dlg.Info($"'{it.Name}'은(는) 그룹으로 추가된 폴더이거나 안에 그룹이 있어 삭제할 수 없습니다. 먼저 그 그룹을 삭제하십시오.");
            return;
        }
        var what = isDir ? "폴더와 그 안의 파일을 모두" : "파일을";
        var question = ExternalDrives.IsOnExternal(target, App.Drives)
            ? $"'{it.Name}' {what} 삭제하시겠습니까?\n\n외장 저장소의 파일은 휴지통에 들어가지 않아 복원하지 못할 수 있습니다."
            : $"'{it.Name}' {what} 휴지통으로 이동하시겠습니까?\n\n실제 파일이 삭제됩니다. 휴지통에서 복원할 수 있습니다.";
        if (!Dlg.Confirm("파일 삭제", question, "삭제")) return;

        var error = Launcher.Recycle(target);
        if (error != null) { Dlg.Info($"삭제할 수 없습니다. 파일은 변경되지 않았습니다.\n{error}"); return; }
        if (!g.IsFolder)
        {
            g.Items.Remove(it);
            App.Save();
        }
        ShowGroup(g);
    }

    /// <summary>가로 한 줄에 보일 최대 그룹·아이콘 수. 넘치는 것은 세로로 스크롤한다.</summary>
    void ChooseSingleRowMax(string noun, int current, Action<int> apply)
    {
        void Set(int max)
        {
            apply(max);
            App.Save();
            ShowSettings();
        }
        var menu = new List<Mi> { Mi.Of("화면에 맞게", () => Set(0), check: current == 0) };
        menu.AddRange(new[] { 3, 4, 5, 6, 8 }.Select(n => Mi.Of($"{n}개", () => Set(n), check: current == n)));
        menu.Add(Mi.Line());
        menu.Add(Mi.Of("직접 입력...", () =>
        {
            var text = Dlg.Input($"한 줄 최대 {noun} 수", current > 0 ? current.ToString() : "5",
                $"{GridSize.MinSingleRowMax}~{GridSize.MaxColumns} 사이의 숫자를 입력하십시오. 넘치는 {noun}은(는) 스크롤하여 볼 수 있습니다. 화면에 들어가지 않으면 들어가는 만큼만 표시합니다.");
            if (text == null) return;
            if (GridSize.TryParseSingleRowMax(text, out var n)) Set(n);
            else Dlg.Info($"{GridSize.MinSingleRowMax}~{GridSize.MaxColumns} 사이의 숫자를 입력하십시오.");
        }));
        PopupMenu.ShowAt(MouseDip(), menu);
    }

    /// <summary>배열 고르기: 자주 쓰는 배열 또는 직접 입력.</summary>
    void ChooseGrid(string title, GridSize current, Action<GridSize> apply, GridSize[] presets = null, int maxSize = 0, Action after = null, Mi first = null)
    {
        void Set(GridSize g)
        {
            apply(g);
            App.Save();
            (after ?? ShowSettings)();
        }
        var menu = (presets ?? new[] { GridSize.SingleRow, new GridSize(3, 3), new GridSize(4, 4), new GridSize(5, 5) })
            .Select(g => Mi.Of(g.ToString(), () => Set(g), check: g == current)).ToList();
        if (first != null) menu.Insert(0, first);
        menu.Add(Mi.Line());
        menu.Add(Mi.Of("직접 입력...", () =>
        {
            var text = Dlg.Input(title, current.IsSingleRow ? "2,6" : $"{current.Rows},{current.Columns}",
                "행,열 순서로 쉼표를 넣어 입력하십시오.\n예: 2,6 (2행 6열)");
            if (text == null) return;
            if (GridSize.TryParse(text, out var g) && (maxSize == 0 || (g.Columns <= maxSize && g.Rows <= maxSize))) Set(g);
            else Dlg.Info($"배열을 확인하십시오. 행은 1~{(maxSize > 0 ? maxSize : GridSize.MaxRows)}, 열은 1~{(maxSize > 0 ? maxSize : GridSize.MaxColumns)}까지 입력할 수 있습니다. 예: 2,6 (2행 6열)");
        }));
        PopupMenu.ShowAt(MouseDip(), menu);
    }

    void SettingRow(string text, string value, Action click)
    {
        var row = new DockPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        if (value != null)
        {
            var v = Ui.Label(value, 12, Ui.SubText);
            DockPanel.SetDock(v, Dock.Right);
            row.Children.Add(v);
        }
        row.Children.Add(Ui.Label(text, 13, Ui.Text));
        var btn = Ui.Button(row, double.NaN, 44, 10, click);
        btn.Margin = new Thickness(-10, 0, -10, 0);
        _root.Children.Add(btn);
    }

    /// <summary>목록 그룹을 폴더나 zip으로 내보낸다. 원본은 복사만 한다.</summary>
    async void Export(Group g, bool zip)
    {
        string dest;
        if (zip)
        {
            var d = new SaveFileDialog { Title = "압축 파일 저장", FileName = Exporter.SafeName(g.Name) + ".zip", Filter = "압축 파일 (*.zip)|*.zip" };
            if (Ui.Modal(d) != true) return;
            dest = d.FileName;
        }
        else
        {
            dest = PickFolder("내보낼 위치 선택");
            if (dest == null) return;
        }

        Ui.Busy++;
        try
        {
            var report = await Task.Run(() => zip ? Exporter.ToZip(g, dest) : Exporter.ToFolder(g, dest));
            ShowToast($"'{g.Name}' 그룹을 내보냈습니다.", null, null);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + report.Output + "\"") { UseShellExecute = true });
            ReportFailures(report.Failed.Select(f => $"{Path.GetFileName(f.Target)}: {f.Reason}").ToList());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dlg.Info("내보낼 수 없습니다.\n" + e.Message);
        }
        finally { Ui.Busy--; }
    }

    /// <summary>주소를 입력해 사이트를 추가한다.</summary>
    void AddSite(Group g)
    {
        var address = Dlg.Input("사이트 추가: 주소 입력", "https://");
        if (address == null) return;
        if (Launcher.FromUrl(address) is not { } it) { Dlg.Info("주소를 확인하십시오."); return; }
        var name = Dlg.Input("사이트 이름", it.Name);
        if (name != null) it.Name = name;
        if (g.IsFolder)
        {
            try { Exporter.WriteUrlFile(it, g.FolderPath); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Dlg.Info("사이트를 추가할 수 없습니다.\n" + e.Message); return; }
        }
        else
        {
            g.Items.Add(it);
            App.Save();
        }
        ShowGroup(g);
    }

    /// <summary>사이트를 작업표시줄에 고정할 수 있게 바로 가기를 만들고 탐색기로 보여 준다. 고정은 사용자가 직접 한다.</summary>
    void MakePinLink(Item it)
    {
        var exe = Launcher.DefaultBrowser();
        if (exe == null) { Dlg.Info("기본 브라우저를 찾을 수 없습니다."); return; }
        Directory.CreateDirectory(App.P.LinksDir);
        var lnk = Path.Combine(App.P.LinksDir, FolderOps.UniqueName(App.P.LinksDir, Exporter.SafeName(it.Name) + ".lnk"));
        var icon = Launcher.IconFileFor(it);
        if (!Launcher.CreateShortcut(lnk, exe, SiteIcon.AppArgs(exe, it.Target) ?? it.Target, icon))
        {
            Dlg.Info("바로 가기를 만들 수 없습니다.");
            return;
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + lnk + "\"") { UseShellExecute = true });
        Dlg.Info("탐색기에서 선택된 바로 가기를 마우스 오른쪽 단추로 클릭한 다음 [작업 표시줄에 고정]을 선택하십시오.\n메뉴에 없으면 [추가 옵션 표시]를 먼저 선택하십시오.", "작업 표시줄에 고정");
    }

    List<Mi> GroupMenu(Group g)
    {
        var menu = new List<Mi>
        {
            Mi.Of("열기", () => ShowGroup(g)),
            Mi.Of("이름 변경", () => Rename(g)),
        };
        if (g.IsFolder && Directory.Exists(g.FolderPath)) menu.Add(Mi.Of("폴더 추가", () => AddFolder(g)));
        menu.Add(Mi.Of("사이트 추가", () => AddSite(g)));
        menu.Add(Mi.Line());
        menu.Add(Mi.Of("아이콘 배열", () => ChooseGroupPreview(g), note: Cfg.PreviewOf(g).ToString()));
        menu.Add(Mi.Of("그룹 커버 추가...", () => PickCover(g), note: "사진이나 GIF를 그룹 칸에 표시합니다."));
        if (g.CoverImage != null) menu.Add(Mi.Of("그룹 커버 제거", () => SetCover(g, null)));
        if (g.IsFolder && Storage.IsOnDesktop(g.FolderPath, Launcher.Desktops) && Directory.Exists(g.FolderPath))
            menu.Add(Mi.Of("저장소로 이동", () => MoveGroupsToStorage(new List<Group> { g }), note: "폴더를 옮겨 바탕화면에서 없앱니다."));
        if (!g.IsFolder)
        {
            menu.Add(Mi.Line());
            menu.Add(Mi.Of("폴더로 내보내기", () => Export(g, zip: false), note: "파일을 새 폴더에 복사합니다."));
            menu.Add(Mi.Of("압축 파일로 내보내기", () => Export(g, zip: true), note: "파일을 zip 하나로 묶습니다."));
        }
        if (g.IsFolder)
        {
            menu.Add(Mi.Line());
            menu.Add(Mi.Of("이동 전 확인", () => { g.MoveWithoutAsking = !g.MoveWithoutAsking; App.Save(); }, check: !g.MoveWithoutAsking, note: "파일을 놓을 때 이동·복사 여부를 묻습니다."));
        }
        menu.AddRange(GroupDeleteItems(g));
        return menu;
    }

    IEnumerable<Mi> GroupDeleteItems(Group g) => new[]
    {
        Mi.Line(),
        Mi.Of("그룹 삭제", () => { if (g.IsFolder) DeleteFolderGroup(g); else DeleteListGroup(g); },
            note: g.IsFolder ? "실제 폴더에 연결된 그룹입니다." : "원본 파일은 삭제되지 않습니다."),
    };

    void DeleteListGroup(Group g)
    {
        if (IsMoving(g)) return;
        if (!Dlg.Confirm("그룹 삭제", $"'{g.Name}' 그룹을 삭제하시겠습니까?\n원본 파일은 삭제되지 않습니다.", "삭제")) return;
        RemoveGroup(g);
    }

    /// <summary>이 그룹의 칸 안 아이콘 배열을 고른다.</summary>
    void ChooseGroupPreview(Group g) =>
        ChooseGrid("아이콘 배열", Cfg.PreviewOf(g), x => g.PreviewGrid = x,
            new[] { new GridSize(2, 2), new GridSize(3, 3), new GridSize(4, 4) }, GridSize.MaxPreview, ShowHome,
            Mi.Of("전체 설정 사용", () => { g.PreviewGrid = null; App.Save(); ShowHome(); }, check: g.PreviewGrid == null));

    /// <summary>사진이나 GIF를 골라 그룹 칸에 표시한다.</summary>
    void PickCover(Group g)
    {
        var d = new OpenFileDialog { Title = "그룹 커버 선택", Filter = "사진 및 GIF|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.heic;*.ico|모든 파일|*.*" };
        var path = Ui.Modal(d) == true ? d.FileName : null;
        Activate();
        if (path == null) return;
        try
        {
            var cover = Covers.Install(path, App.P.CoversDir, g.Id);
            if (Icons.Cover(cover) == null)
            {
                Covers.Remove(cover, App.P.CoversDir);
                Dlg.Info("이 파일은 그룹 커버로 사용할 수 없습니다. 사진이나 GIF 파일을 선택하십시오.");
                return;
            }
            SetCover(g, cover);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Dlg.Info("이 파일은 그룹 커버로 사용할 수 없습니다.\n" + e.Message); }
    }

    /// <summary>그룹 폴더 안에 새 폴더를 만든다.</summary>
    void AddFolder(Group g)
    {
        var name = Dlg.Input("폴더 추가: 폴더 이름 입력", "새 폴더");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!Directory.Exists(g.FolderPath)) // 없어진 폴더를 새 폴더와 함께 다시 만들지 않는다
        {
            Dlg.Info("폴더가 이동되었거나 삭제되었습니다. 새 폴더를 만들지 않았습니다.");
            if (_open == g) ShowGroup(g);
            return;
        }
        try { FolderOps.NewSubfolder(g.FolderPath, name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Dlg.Info("폴더를 만들 수 없습니다.\n" + e.Message); return; }
        if (_open == g) ShowGroup(g);
        else ShowHome();
    }

    void SetCover(Group g, string cover)
    {
        Covers.Remove(g.CoverImage, App.P.CoversDir);
        g.CoverImage = cover;
        Icons.ForgetCover(cover); // 지운 사본의 이름을 다시 쓸 수 있어 예전 그림이 남지 않게 한다
        App.Save();
        ShowHome();
    }

    /// <summary>폴더 그룹 삭제: 진짜 파일이 걸린 일이라 경고하고, 그룹만 지울지 폴더까지 지울지 고르게 한다.</summary>
    void DeleteFolderGroup(Group g)
    {
        if (IsMoving(g)) return;
        var count = FolderOps.List(g.FolderPath).Count;
        bool external = ExternalDrives.IsOnExternal(g.FolderPath, App.Drives);
        var warning = $"⚠ 경고: 이 그룹은 실제 폴더에 연결되어 있습니다.\n{g.FolderPath}\n항목 {count}개\n\n"
                    + "• 그룹 삭제: 그룹만 삭제되며 폴더와 파일은 유지됩니다.\n"
                    + (external ? "• 폴더 삭제: 폴더와 포함된 파일을 모두 삭제합니다. 외장 저장소이므로 복원하지 못할 수 있습니다."
                                : "• 폴더 삭제: 폴더와 포함된 파일을 모두 휴지통으로 이동합니다.");
        bool holdsOthers = GroupOut.ContainsOthers(Cfg, g); // 폴더를 지우면 안의 저장소나 다른 그룹도 사라진다
        bool canDelete = Directory.Exists(g.FolderPath) && !Launcher.IsProtectedFolder(g.FolderPath) && !holdsOthers;
        if (!canDelete && Directory.Exists(g.FolderPath))
            warning += holdsOthers ? "\n\n이 폴더 안에 저장소나 다른 그룹이 있어 폴더는 삭제할 수 없습니다."
                                   : "\n\n이 폴더는 보호된 폴더이므로 삭제할 수 없습니다.";

        var options = canDelete ? new[] { "취소", "폴더 삭제", "그룹 삭제" } : new[] { "취소", "그룹 삭제" };
        var pick = Dlg.Choose("그룹 삭제", warning, options);
        if (pick <= 0) return;

        if (canDelete && pick == 1)
        {
            if (!Dlg.Confirm("삭제 확인", external ? $"'{g.Name}' 폴더의 항목 {count}개를 모두 삭제합니다. 복원하지 못할 수 있습니다. 계속하시겠습니까?" : $"'{g.Name}' 폴더의 항목 {count}개를 모두 휴지통으로 이동합니다. 계속하시겠습니까?", "폴더 삭제")) return;
            var error = Launcher.Recycle(g.FolderPath);
            if (error != null) { Dlg.Info($"삭제할 수 없습니다. 그룹과 파일은 변경되지 않았습니다.\n{error}"); return; }
        }
        RemoveGroup(g);
    }

    void RemoveGroup(Group g)
    {
        Covers.Remove(g.CoverImage, App.P.CoversDir);
        Cfg.Groups.Remove(g);
        App.Save();
        ShowHome();
    }

    // ───────── 끌어다 놓기 ─────────
    void OnDragOver(object sender, DragEventArgs e)
    {
        ClearDropMarks(); // 아이콘이 받지 않은 곳: 막대나 "넣기" 표시가 남지 않게
        bool ok = _open != null || e.Data.GetDataPresent(DragFormat) || e.Data.GetDataPresent(GroupDragFormat)
               || (_atHome && FolderGroups.ContainsFolder(DroppedPaths(e.Data))); // 그룹 칸 밖에 놓은 폴더 → 새 폴더 그룹
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    static string[] DroppedPaths(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] paths ? paths : Array.Empty<string>();

    /// <summary>그룹 목록 화면의 빈 곳에 폴더를 놓으면 그 폴더와 연결된 폴더 그룹을 만든다. 폴더는 옮기지 않는다.</summary>
    void AddFolderGroups(IDataObject data)
    {
        var (added, linked) = FolderGroups.FromPaths(DroppedPaths(data), Cfg.Groups);
        if (added.Count == 0 && linked.Count == 0) return;
        Cfg.Groups.AddRange(added);
        if (added.Count > 0) App.Save();
        ShowHome();

        var text = added.Count switch
        {
            0 => $"이미 등록된 폴더입니다: {linked[0]}",
            1 => $"폴더 그룹 '{added[0].Name}'을(를) 추가했습니다.",
            _ => $"폴더 그룹 {added.Count}개를 추가했습니다.",
        };
        ShowToast(text, null, null);

        // 바탕화면 폴더는 저장소로 옮겨 바탕화면에서 없앨지 묻는다
        var onDesktop = added.Where(g => Storage.IsOnDesktop(g.FolderPath, Launcher.Desktops)).ToList();
        if (onDesktop.Count > 0) MoveGroupsToStorage(onDesktop);
    }

    /// <summary>그룹 안 폴더를 그 자리에 둔 채 연결된 폴더 그룹으로 추가한다. 보던 화면은 그대로다.</summary>
    void AddAsGroup(Group g, Item it)
    {
        if (!Directory.Exists(it.Target))
        {
            Dlg.Info("폴더가 이동되었거나 삭제되었습니다.");
            ShowGroup(g);
            return;
        }
        var (added, linked) = FolderGroups.FromPaths(new[] { it.Target }, Cfg.Groups);
        if (added.Count == 0)
        {
            ShowToast(linked.Count > 0 ? $"이미 그룹으로 추가된 폴더입니다: {linked[0]}" : "그룹으로 추가할 수 없습니다.", null, null);
            return;
        }
        Cfg.Groups.AddRange(added);
        App.Save();
        ShowToast($"'{added[0].Name}'을(를) 그룹으로 추가했습니다.", null, null);
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        NoteDrop();
        if (e.Data.GetDataPresent(GroupDragFormat)) // 칸 사이 빈 곳에 놓아도 지금 빈자리로 들어간다
        {
            CommitGroupDrag();
            return;
        }
        if (e.Data.GetDataPresent(DragFormat))
        {
            if (_open is { IsFolder: false }) MoveItem(_open, (int)e.Data.GetData(DragFormat), _open.Items.Count);
            // 아이콘이 받지 않은 빈 곳에 놓으면 막대가 없으므로 순서는 그대로다
            return;
        }
        if (_atHome) { AddFolderGroups(e.Data); return; }
        if (_open is not { } g) return;
        if (g.IsFolder) { DropOnFolder(g, e.Data); return; }
        var items = Launcher.FromDrop(e.Data);
        if (items.Count == 0) return;
        g.Items.AddRange(items);
        App.Save();
        ShowGroup(g);
    }

    // ───────── 도우미 ─────────
    /// <summary>화면을 비우고 지금 어느 화면인지 기록한다. 폴더 화면이 아니면 폴더 감시를 멈춘다.</summary>
    void ClearView(bool atHome, Group open = null)
    {
        _atHome = atHome;
        _open = open;
        StopSearch();
        if (open is not { IsFolder: true }) StopWatching();
        _root.Children.Clear();
        _top.Children.Clear();
        SetWidth(PanelLayout.Width);
        _scroll.MinHeight = 0;
        _scroll.MaxHeight = SystemParameters.PrimaryScreenHeight * 0.75;
        _scroll.ScrollToTop();
        _rowStep = 0;
    }

    /// <summary>뒤로 버튼 + 제목. onTitle을 주면 제목을 눌러 이름을 바꿀 수 있다.</summary>
    static DockPanel Header(string title, Action back, string backTip, Action onTitle = null)
    {
        var header = new DockPanel { Height = 24, Margin = new Thickness(0, 0, 0, PanelLayout.Padding) };
        var backBtn = Ui.Button(Ui.Glyph(Ui.GlyphBack, 18, 2), 36, 36, 10, back, backTip);
        backBtn.Margin = new Thickness(-9, -6, 0, -6); // 화살표가 왼쪽 끝과 나란하게
        Panel.SetZIndex(backBtn, 1); // 제목 바탕이 왼쪽으로 조금 겹치므로, 겹친 곳은 뒤로 단추가 받는다
        header.Children.Add(backBtn);
        var t = Ui.Label(title, 16, Ui.Text, FontWeights.Medium);
        // 이름을 바꿀 수 있는 제목만 버튼처럼 밝아진다 (안쪽 폴더 제목은 눌러도 아무 일이 없다)
        header.Children.Add(onTitle != null ? Ui.TitleButton(t, onTitle, "클릭하여 이름 변경", Cursors.IBeam) : t);
        return header;
    }

    string PickFolder(string title)
    {
        var d = new OpenFolderDialog { Title = title };
        var path = Ui.Modal(d) == true ? d.FolderName : null;
        Activate();
        return path;
    }

    /// <summary>그룹의 항목. 폴더 그룹은 폴더를 직접 읽는다.</summary>
    static IEnumerable<Item> ItemsOf(Group g) =>
        g.IsFolder ? OrderedPaths(g).Select(Launcher.FromPath) : g.Items;

    static Point MouseDip()
    {
        var (x, y) = Native.CursorPos();
        return new Point(x * Native.PixelToDip, y * Native.PixelToDip);
    }
}
