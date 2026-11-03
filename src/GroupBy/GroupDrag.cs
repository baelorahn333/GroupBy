using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GroupBy;

/// <summary>그룹 순서 바꾸기: 끄는 동안 다른 칸들이 비켜나고, 놓으면 빈자리로 들어간다. 패널 밖에 놓거나 Esc면 그대로다.</summary>
partial class GroupPanel
{
    WrapPanel _groupGrid;
    FrameworkElement _dragTile;
    Group _dragGroup;
    List<Group> _dragOrder; // 지금 화면에 보이는 순서 (놓을 때만 저장한다)

    void StartGroupDrag(FrameworkElement tile, FrameworkElement stack, FrameworkElement slot, Group g)
    {
        var ghost = GhostOf(stack);
        BeginGroupDrag(tile, stack, slot, g);
        ghost.IsOpen = true;
        MoveGhost(ghost);
        GiveFeedbackEventHandler follow = (s, e) => MoveGhost(ghost);
        tile.GiveFeedback += follow;
        try { DragDrop.DoDragDrop(tile, new DataObject(GroupDragFormat, g.Id), DragDropEffects.Move); }
        finally
        {
            tile.GiveFeedback -= follow;
            ghost.IsOpen = false;
            EndGroupDrag();
        }
    }

    void BeginGroupDrag(FrameworkElement tile, FrameworkElement stack, FrameworkElement slot, Group g)
    {
        _dragTile = tile;
        _dragGroup = g;
        _dragOrder = Cfg.Groups.ToList();
        stack.Visibility = Visibility.Hidden;
        slot.Visibility = Visibility.Visible;
    }

    /// <summary>다른 칸 위에 오면 빈자리를 그 칸의 자리로 옮긴다. 그 칸은 옆으로 밀려난다.</summary>
    void GroupDragOver(FrameworkElement over, Group overGroup)
    {
        if (_dragOrder == null || !GroupOrder.Move(_dragOrder, _dragGroup.Id, overGroup.Id)) return;
        int index = _groupGrid.Children.IndexOf(over);
        _groupGrid.Children.Remove(_dragTile);
        _groupGrid.Children.Insert(index, _dragTile);
    }

    void CommitGroupDrag()
    {
        if (_dragOrder == null) return;
        Cfg.Groups = _dragOrder;
        App.Save();
    }

    void EndGroupDrag()
    {
        _dragTile = null;
        _dragGroup = null;
        _dragOrder = null;
        if (!_closed) ShowHome();
    }

    /// <summary>마우스를 따라다니는 칸 그림. 마우스 입력을 통과시켜 아래 칸들이 끌기를 받게 한다.</summary>
    static Popup GhostOf(FrameworkElement stack)
    {
        var bmp = new RenderTargetBitmap((int)(stack.ActualWidth * 2), (int)(stack.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(stack);
        bmp.Freeze();
        var image = new Image { Source = bmp, Width = stack.ActualWidth, Height = stack.ActualHeight, Opacity = 0.9, IsHitTestVisible = false };
        var ghost = new Popup { AllowsTransparency = true, Placement = PlacementMode.Absolute, IsHitTestVisible = false, Child = image };
        ghost.Opened += (s, e) =>
        {
            if (PresentationSource.FromVisual(image) is HwndSource src) Native.MakeClickThrough(src.Handle);
        };
        return ghost;
    }

    static void MoveGhost(Popup ghost)
    {
        var (x, y) = Native.CursorPos();
        var child = (FrameworkElement)ghost.Child;
        ghost.HorizontalOffset = x * Native.PixelToDip - child.Width / 2;
        ghost.VerticalOffset = y * Native.PixelToDip - L.BoxSize / 2;
    }
}
