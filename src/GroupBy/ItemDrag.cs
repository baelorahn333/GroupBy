using System.IO;
using System.Windows;
using System.Windows.Controls;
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
    bool _itemOrderMoved;
    DateTime _lastDragScroll = DateTime.MinValue;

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

    /// <summary>다른 아이콘 위에 오면 끄는 아이콘을 그 자리로 옮긴다.</summary>
    void ItemDragOver(FrameworkElement over, Item overItem)
    {
        if (_dragItemPaths == null || !ReferenceEquals(_dragItemTile.Parent, _itemGrid)) return; // 끄는 중에 화면이 다시 그려졌다
        int index = _itemGrid.Children.IndexOf(over);
        if (index < 0 || !ItemOrder.Move(_dragItemPaths, _dragItemPath, PathOf(overItem))) return;
        _itemOrderMoved = true;
        _itemGrid.Children.Remove(_dragItemTile);
        _itemGrid.Children.Insert(index, _dragItemTile);
    }

    /// <summary>패널 안에 놓았으면 순서를 저장한다. 밖에 놓거나 취소하면 원래대로 다시 그린다.</summary>
    void EndItemDrag(Group g)
    {
        if (_itemOrderDropped && _itemOrderMoved && _dragItemPaths != null) // 움직이지 않았으면 이름순을 그대로 둔다
        {
            g.ItemOrder = ItemOrder.Names(_dragItemPaths);
            App.Save();
        }
        _dragItemTile = null;
        _dragItemPath = null;
        _dragItemPaths = null;
        _itemOrderDropped = false;
        _itemOrderMoved = false;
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
