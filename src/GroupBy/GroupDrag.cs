using System.IO;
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
        if (Ui.Busy != 0) return; // 파일을 옮기는 중에는 끝난 뒤 화면이 다시 그려지므로 끌지 않는다
        var ghost = GhostOf(stack);
        BeginGroupDrag(tile, stack, slot, g);
        ghost.IsOpen = true;
        MoveGhost(ghost);
        GiveFeedbackEventHandler follow = (s, e) =>
        {
            MoveGhost(ghost);
            DragAutoScroll();
        };

        // 탐색기·바탕화면에 놓으면 탐색기가 처리하기 전에 가로채서 이동·복사·취소를 묻는다
        IntPtr droppedOn = IntPtr.Zero;
        string droppedClass = null;
        (int X, int Y) droppedAt = default;
        QueryContinueDragEventHandler query = (s, e) =>
        {
            if (e.EscapePressed || (e.KeyStates & DragDropKeyStates.LeftMouseButton) != 0) return;
            var (window, cls) = Native.WindowAtCursor();
            if (!g.IsFolder || !FocusRule.AsksOnDropOver(cls)) return;
            droppedOn = window;
            droppedClass = cls;
            droppedAt = Native.CursorPos();
            e.Action = DragAction.Cancel;
            e.Handled = true;
        };

        var data = new DataObject(GroupDragFormat, g.Id);
        if (g.IsFolder && Directory.Exists(g.FolderPath))
        {
            data.SetData(DataFormats.FileDrop, new[] { g.FolderPath }); // 다른 프로그램에 놓으면 복사해 간다
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(1)));
        }
        tile.GiveFeedback += follow;
        tile.QueryContinueDrag += query;
        try { DragDrop.DoDragDrop(tile, data, DragDropEffects.Copy); } // 다른 프로그램이 원본을 옮기지 못하게 복사만 허용한다
        finally
        {
            tile.GiveFeedback -= follow;
            tile.QueryContinueDrag -= query;
            ghost.IsOpen = false;
            EndGroupDrag();
        }
        if (droppedOn != IntPtr.Zero) AskGroupOut(g, droppedOn, droppedClass, droppedAt.X, droppedAt.Y);
    }

    /// <summary>놓은 폴더를 찾아 이동·복사·취소를 묻는다.</summary>
    void AskGroupOut(Group g, IntPtr window, string windowClass, int x, int y)
    {
        var target = Launcher.FolderAtPoint(window, windowClass, x, y);
        if (target == null) { Dlg.Info("이 위치로는 내보낼 수 없습니다. 탐색기의 파일 목록이나 바탕화면에 놓으십시오."); return; }
        if (!Directory.Exists(g.FolderPath)) { Dlg.Info("그룹 폴더를 찾을 수 없습니다.\n" + g.FolderPath); return; }

        bool holdsOthers = GroupOut.ContainsOthers(Cfg, g); // 옮기면 저장소나 다른 그룹이 함께 끊어진다
        var choice = GroupOut.ChoiceFor(g.FolderPath, target, Launcher.IsProtectedFolder(g.FolderPath) || holdsOthers);
        if (choice == GroupOutChoice.Refuse) { Dlg.Info("그룹 폴더를 자신의 안으로 내보낼 수 없습니다."); return; }

        var note = choice == GroupOutChoice.MoveOrCopy ? "\n\n• 이동: 폴더를 옮기고 그룹을 삭제합니다.\n• 복사: 사본을 만들고 그룹을 유지합니다."
            : holdsOthers ? "\n\n이 폴더 안에 저장소나 다른 그룹이 있어 복사만 할 수 있습니다. 그룹은 유지됩니다."
            : "\n\n복사만 할 수 있습니다. 그룹은 유지됩니다.";
        var options = choice == GroupOutChoice.MoveOrCopy ? new[] { "취소", "복사", "이동" } : new[] { "취소", "복사" };
        var pick = Dlg.Choose("그룹 내보내기", $"'{g.Name}' 폴더를 다음 위치로 내보내시겠습니까?\n{target}{note}", options);
        if (pick <= 0) return;
        RunGroupOut(g, target, pick == 2 ? TransferMode.Move : TransferMode.Copy);
    }

    async void RunGroupOut(Group g, string target, TransferMode mode)
    {
        var from = g.FolderPath;
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        _moving.Add(g);
        TransferResult r;
        try { r = await Task.Run(() => FolderOps.Transfer(from, target, mode, null)); }
        finally
        {
            Ui.Busy--;
            _moving.Remove(g);
        }
        HideToast();
        if (!r.Ok) { ReportFailures(new() { $"{g.Name}: {r.Error}" }); return; }

        if (mode == TransferMode.Copy)
        {
            ShowToast($"{g.Name} 폴더를 복사했습니다.", null, null);
            return;
        }
        // 다른 드라이브로 옮기다 원본을 다 지우지 못했으면 파일이 양쪽에 있으므로 그룹을 남겨 둔다
        if (r.Error.Length > 0)
        {
            Dlg.Info($"{g.Name}: {r.Error}\n그룹은 유지했습니다.\n복사된 위치: {r.Dest}");
            return;
        }

        int index = Cfg.Groups.IndexOf(g);
        Cfg.Groups.Remove(g);
        App.Save();
        if (_closed) return;
        ShowHome();
        ShowToast($"{g.Name} 폴더를 이동했습니다.", "실행 취소", () => UndoGroupOut(g, index, r.Dest, from));
    }

    async void UndoGroupOut(Group g, int index, string moved, string from)
    {
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        TransferResult back;
        try { back = await Task.Run(() => FolderOps.TransferAs(moved, Path.GetDirectoryName(from), Path.GetFileName(from), TransferMode.Move)); }
        finally { Ui.Busy--; }
        HideToast();
        if (!back.Ok) { Dlg.Info($"실행 취소할 수 없습니다. 폴더는 {moved}에 있습니다.\n{back.Error}"); return; }
        GroupOut.Restore(Cfg, g, index, back.Dest);
        App.Save();
        if (!_closed) ShowHome();
        if (back.Error.Length > 0) Dlg.Info($"{g.Name}: {back.Error}");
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
        if (!_closed) KeepingScroll(ShowHome);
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
        ghost.VerticalOffset = y * Native.PixelToDip - Math.Min(L.BoxSize, child.Height) / 2; // 그룹은 상자 가운데, 아이콘은 그림 가운데를 잡는다
    }
}
