using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GroupBy;

/// <summary>폴더 그룹의 아이콘 순서 바꾸기와, 끄는 동안 위아래로 스크롤하기.</summary>
partial class GroupPanel
{
    WrapPanel _itemGrid;
    FrameworkElement _dragItemTile;
    string _dragItemPath;
    List<string> _dragItemPaths; // 지금 화면에 보이는 순서 (놓을 때만 저장한다)
    bool _itemOrderDropped;
    (string Path, bool After)? _insertAt; // 놓으면 들어갈 자리 (이 아이콘의 앞 또는 뒤)
    Canvas _dropLayer; // 아이콘 위에 겹쳐 그리는 막대·"넣기" 표시
    FrameworkElement _markTile; bool _markInto, _markAfter; // 지금 보이는 표시 (같으면 다시 그리지 않는다)
    DateTime _lastDragScroll = DateTime.MinValue;
    string _dragOutPath;   // 끌고 있는 항목의 경로 (자기 자신에게 넣지 않게)
    string _dropIntoFolder; // 끌던 항목을 넣을 폴더 (끌기가 끝난 뒤 옮긴다)

    /// <summary>
    /// 패널 안에서 끈 항목을 같은 그룹의 폴더 안으로 옮긴다. 묻지 않고 옮기되 바로 실행 취소할 수 있다.
    /// 프로그램·바로 가기도 옮긴다(같은 그룹 안에서 자리만 바꾸므로 복사로 바꾸지 않는다).
    /// </summary>
    void MoveIntoFolder(Group g, Item it, string folder)
    {
        if (IsMoving(g)) return;
        var path = PathOf(it); // 끌어낼 때 쓰는 임시 바로 가기가 아니라 그룹 폴더 안의 실제 파일
        if (!File.Exists(path) && !Directory.Exists(path)) { Dlg.Info($"'{it.Name}'을(를) 찾을 수 없습니다. 이동되었거나 삭제되었습니다."); return; }
        if (Directory.Exists(path) && Launcher.IsProtectedFolder(path))
        {
            Dlg.Info($"'{it.Name}'은(는) 보호된 폴더이므로 옮길 수 없습니다.");
            return;
        }
        if (Directory.Exists(path) && GroupOut.HoldsGroups(Cfg, path)) // 옮기면 그 그룹의 폴더를 찾을 수 없게 된다
        {
            Dlg.Info($"'{it.Name}'은(는) 그룹 폴더이거나 안에 저장소나 다른 그룹이 있어 옮길 수 없습니다.");
            return;
        }
        if (!Directory.Exists(folder)) { Dlg.Info("폴더가 이동되었거나 삭제되었습니다."); return; }
        RunTransfer(g.Inner(folder), new List<string> { path }, TransferMode.Move);
    }

    /// <summary>우클릭 "폴더로 이동": 같은 그룹 안의 폴더 목록에서 골라 옮긴다. 화면에 보이지 않는 깊은 폴더로도 보낼 수 있다.</summary>
    Mi MoveToFolderMenu(Group g, Item it) => Mi.Of("폴더로 이동...", () => ShowMoveTargets(g, it), note: "그룹 안의 폴더를 골라 옮깁니다.");

    /// <summary>폴더 목록은 USB·네트워크에서 느릴 수 있어 고른 뒤에 뒤에서 읽고, 다 읽으면 목록을 띄운다.</summary>
    async void ShowMoveTargets(Group g, Item it)
    {
        var root = g.Root.FolderPath;
        var path = PathOf(it);
        var at = MouseDip();
        List<string> targets;
        Ui.Busy++; // 읽는 동안 패널이 닫히지 않게
        try { targets = await Task.Run(() => Directory.Exists(root) ? FolderTree.MoveTargets(root, path) : new List<string>()); }
        finally { Ui.Busy--; }
        if (_closed) return;
        PopupMenu.ShowAt(at, MoveTargetItems(g, it, targets));
    }

    List<Mi> MoveTargetItems(Group g, Item it, List<string> targets)
    {
        if (targets.Count == 0) return new List<Mi> { Mi.Of("옮길 수 있는 폴더가 없습니다.", null, enabled: false) };
        var root = g.Root.FolderPath;
        var items = targets.Select(f => Mi.Of(FolderTree.Label(root, f, g.Root.Name), () => MoveIntoFolder(g, it, f))).ToList();
        if (targets.Count >= FolderTree.MaxTargets) items.Add(Mi.Of($"폴더가 많아 {FolderTree.MaxTargets}개까지 표시합니다.", null, enabled: false));
        return items;
    }

    static List<string> OrderedPaths(Group g) => ItemOrder.Sort(FolderOps.List(g.FolderPath), g.ItemOrder);

    static string PathOf(Item it) => it.SourceFile ?? it.Target;

    /// <summary>그룹 칸과 같은 모습: 아이콘은 마우스를 따라가고, 있던 자리는 점선 빈자리가 된다.</summary>
    void BeginItemDrag(Border tile, FrameworkElement stack, FrameworkElement slot, Group g, Item it)
    {
        _dragItemTile = tile;
        _dragItemPath = PathOf(it);
        _dragItemPaths = OrderedPaths(g);
        _itemOrderDropped = false;
        tile.Background = System.Windows.Media.Brushes.Transparent;
        stack.Visibility = Visibility.Hidden;
        slot.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// 순서 바꾸기: 아이콘은 그대로 두고, 놓으면 들어갈 자리에 세로 막대를 보여 준다.
    /// 아이콘의 왼쪽 절반이면 그 앞, 오른쪽 절반이면 그 뒤다. 순서가 바뀌지 않는 자리면 막대를 숨긴다.
    /// </summary>
    void ShowInsertBar(FrameworkElement tile, Item over, double x)
    {
        bool after = x > tile.ActualWidth / 2;
        if (ReferenceEquals(_markTile, tile) && !_markInto && _markAfter == after) return; // 같은 자리면 다시 그리지 않는다
        HideDropMarks();
        _insertAt = null;
        _markTile = tile;
        _markInto = false;
        _markAfter = after;
        if (_dragItemPaths == null || _dropLayer == null || !tile.IsDescendantOf(_dropLayer.Parent as Visual)) return; // 끄는 중에 화면이 다시 그려졌다
        if (!ItemOrder.MoveNear(_dragItemPaths.ToList(), _dragItemPath, PathOf(over), after)) return;
        _insertAt = (PathOf(over), after);
        var p = tile.TranslatePoint(new Point(0, 0), _dropLayer);
        var bar = new Border { Width = 3, Height = Math.Max(10, tile.ActualHeight - 16), CornerRadius = new CornerRadius(1.5), Background = Ui.Text };
        Canvas.SetLeft(bar, (after ? p.X + tile.ActualWidth : p.X) - 1.5);
        Canvas.SetTop(bar, p.Y + 8);
        _dropLayer.Children.Add(bar);
    }

    /// <summary>폴더에 넣기: 폴더 칸에 테두리를 두르고 "'이름'에 넣기"를 띄운다.</summary>
    void ShowIntoFolder(FrameworkElement tile, Item folder)
    {
        if (ReferenceEquals(_markTile, tile) && _markInto) return;
        HideDropMarks();
        _insertAt = null;
        _markTile = tile;
        _markInto = true;
        if (_dropLayer == null || !tile.IsDescendantOf(_dropLayer.Parent as Visual)) return;
        var p = tile.TranslatePoint(new Point(0, 0), _dropLayer);
        var ring = new Border
        {
            Width = tile.ActualWidth, Height = tile.ActualHeight, CornerRadius = new CornerRadius(12),
            BorderBrush = Ui.Text, BorderThickness = new Thickness(2),
        };
        Canvas.SetLeft(ring, p.X);
        Canvas.SetTop(ring, p.Y);
        _dropLayer.Children.Add(ring);

        var text = Ui.Label($"'{folder.Name}'에 넣기", 12, Ui.Tint, FontWeights.SemiBold);
        text.MaxWidth = 180;
        var badge = new Border { Background = Ui.Text, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 3, 8, 4), Child = text };
        badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = badge.DesiredSize;
        double maxLeft = Math.Max(0, _dropLayer.ActualWidth - size.Width);
        Canvas.SetLeft(badge, Math.Clamp(p.X + (tile.ActualWidth - size.Width) / 2, 0, maxLeft));
        Canvas.SetTop(badge, p.Y + tile.ActualHeight - size.Height - 2); // 이름 자리에 겹쳐 보인다
        _dropLayer.Children.Add(badge);
    }

    /// <summary>막대와 "넣기" 표시를 지운다. 놓을 자리(_insertAt)는 그대로 둔다(놓기 직전에 칸을 벗어나도 보였던 자리로 들어가게).</summary>
    void HideDropMarks()
    {
        _dropLayer?.Children.Clear();
        _markTile = null;
    }

    void ClearDropMarks()
    {
        HideDropMarks();
        _insertAt = null;
    }

    /// <summary>패널 안의 막대 자리에 놓았으면 순서를 저장한다. 밖에 놓거나 취소하면 원래대로 다시 그린다.</summary>
    void EndItemDrag(Group g)
    {
        if (_itemOrderDropped && _insertAt is { } at && _dragItemPaths != null && ItemOrder.MoveNear(_dragItemPaths, _dragItemPath, at.Path, at.After))
        {
            g.ItemOrder = ItemOrder.Names(_dragItemPaths);
            App.Save();
        }
        ClearDropMarks();
        _dragItemTile = null;
        _dragItemPath = null;
        _dragItemPaths = null;
        _itemOrderDropped = false;
        if (!_closed && _open == g) KeepingScroll(() => ShowGroup(g));
    }

    /// <summary>다시 그려도 보던 위치를 유지한다.</summary>
    void KeepingScroll(Action draw)
    {
        double offset = _scroll.VerticalOffset;
        draw();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _scroll.ScrollToVerticalOffset(offset)));
    }

    /// <summary>끄는 동안 위아래 가장자리에 가까우면 한 행씩 스크롤한다. 끌기 중에 계속 불린다.</summary>
    void DragAutoScroll()
    {
        if (_closed || PresentationSource.FromVisual(_scroll) == null) return; // 끄는 중에 패널이 닫혔다
        if (_rowStep <= 0 || _scroll.ScrollableHeight <= 1) return;
        if ((DateTime.Now - _lastDragScroll).TotalMilliseconds < 300) return;
        var (x, y) = Native.CursorPos();
        var p = _scroll.PointFromScreen(new Point(x, y));
        if (p.X < 0 || p.X > _scroll.ActualWidth) return;
        int direction = PanelLayout.DragScrollDirection(p.Y, _scroll.ActualHeight);
        if (direction == 0) return;
        _scroll.ScrollToVerticalOffset(PanelLayout.SnapToRow(_scroll.VerticalOffset + direction * _rowStep, _rowStep, _scroll.ScrollableHeight));
        _lastDragScroll = DateTime.Now;
    }
}
