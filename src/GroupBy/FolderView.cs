using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace GroupBy;

/// <summary>폴더 그룹 화면: 진짜 폴더 내용 보기, 파일 넣기(옮기기/복사), 되돌리기 (시안 FolderGroup).</summary>
partial class GroupPanel
{
    FileSystemWatcher _watcher;
    DispatcherTimer _drivePoll;
    DispatcherTimer _goneCheck;
    bool _checkingGone;
    DispatcherTimer _refreshTimer;
    List<string> _pending;  // 옮길지 복사할지 묻는 중인 파일들
    Group _pendingTarget;   // 그 파일들을 넣을 폴더 (폴더 아이콘에 놓았으면 지금 화면의 안쪽 폴더)
    FrameworkElement _confirmCard;
    Border _toast;
    DispatcherTimer _toastTimer;

    void ShowFolder(Group g)
    {
        if (g.IsInner && !Directory.Exists(g.FolderPath))
        {
            MoveTo(g, g.Parent);
            if (!_atHome) ShowToast("폴더가 이동되었거나 삭제되었습니다.", null, null); // 저장소가 빠져 목록으로 갔으면 그 알림을 남긴다
            return;
        }

        var header = g.IsInner ? Header(g.Name, () => MoveTo(g, g.Parent), "한 단계 위로", () => RenameInner(g)) // 안쪽은 실제 폴더 이름을 바꾼다
            : Header(g.Name, ShowHome, "그룹 목록", g.IsDrive ? null : () => Rename(g));
        var openBtn = Ui.Button(Ui.Glyph(Ui.GlyphFolder, 16, 1.6), 36, 36, 10, () => OpenFolder(g), "폴더 열기");
        openBtn.Margin = new Thickness(0, -6, 0, -6);
        DockPanel.SetDock(openBtn, Dock.Right);
        header.Children.Insert(0, openBtn);
        bool expanded = _expandedGroup == g;
        var expandBtn = Ui.Button(Ui.Glyph(expanded ? Ui.GlyphRestore : Ui.GlyphMaximize, 15, 1.6), 36, 36, 10,
            () => { _expandedGroup = expanded ? null : g; ShowGroup(g); }, expanded ? "원래 크기로" : "크게 보기");
        expandBtn.Margin = new Thickness(0, -6, -9, -6);
        DockPanel.SetDock(expandBtn, Dock.Right);
        header.Children.Insert(0, expandBtn);
        var homeBtn = Ui.Button(Ui.Glyph(Ui.GlyphHome, 16, 1.6), 36, 36, 10, ShowHome, "처음 화면으로");
        homeBtn.Margin = new Thickness(0, -6, 0, -6);
        DockPanel.SetDock(homeBtn, Dock.Right);
        header.Children.Insert(2, homeBtn); // 폴더 열기 단추 왼쪽
        header.Margin = new Thickness(0, 0, 0, 4);
        _top.Children.Add(header);

        var trail = Ui.Label(FolderOps.Trail(g.FolderPath), 11, Ui.SubText);
        trail.ToolTip = g.FolderPath;
        trail.Margin = new Thickness(0, 0, 0, PanelLayout.Padding);
        _top.Children.Add(trail);

        if (!Directory.Exists(g.FolderPath))
        {
            StopWatching();
            if (g.IsDrive)
            {
                ShowHome();
                ShowToast("외장 저장소의 연결이 해제되었습니다.", null, null);
                return;
            }
            var msg = Ui.Label("폴더를 찾을 수 없습니다.", 13, Ui.SubText);
            msg.HorizontalAlignment = HorizontalAlignment.Center;
            msg.Margin = new Thickness(0, 12, 0, 12);
            _root.Children.Add(msg);
            var choices = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var relink = Ui.Pill("다시 연결", true, () =>
            {
                if (PickFolder(g.Name + " 폴더 다시 연결") is not { } p) return;
                g.FolderPath = p;
                App.Save();
                ShowGroup(g);
            });
            relink.Margin = new Thickness(0, 0, 8, 0);
            choices.Children.Add(relink);
            choices.Children.Add(Ui.Pill("그룹 삭제", false, () =>
            {
                if (Directory.Exists(g.FolderPath)) { ShowGroup(g); return; } // 그사이 폴더가 돌아왔으면 지우지 않는다
                if (!Dlg.Confirm("그룹 삭제", $"'{g.Name}' 그룹을 삭제하시겠습니까?\n폴더를 찾을 수 없으므로 그룹만 삭제합니다.", "삭제")) return;
                RemoveGroup(g);
            }));
            _root.Children.Add(choices);
            return;
        }

        var items = OrderedPaths(g).Select(Launcher.FromPath).ToList();
        SizeForItems(items.Count);
        if (items.Count == 0)
        {
            // 목록은 못 읽어도 빈 목록이 되므로, 빈 폴더처럼 보이지 않게 구분한다
            var empty = Ui.Label(FolderOps.CanRead(g.FolderPath) ? "파일을 여기로 끌어다 놓으십시오." : "폴더 내용을 읽을 수 없습니다. 권한이 없거나 사용할 수 없는 폴더입니다.", 13, Ui.SubText);
            empty.TextWrapping = TextWrapping.Wrap;
            empty.TextTrimming = TextTrimming.None;
            empty.TextAlignment = TextAlignment.Center;
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Margin = new Thickness(0, 16, 0, 16);
            _root.Children.Add(empty);
        }
        else
        {
            _root.Children.Add(ItemGrid(g, items));
        }

        RefreshFooter();
        Watch(g);
    }

    /// <summary>폴더 아이콘을 같은 패널에서 연다. 못 읽는 폴더는 빈 폴더처럼 보이지 않게 알린다.</summary>
    void OpenInner(Group g, Item it)
    {
        if (!FolderOps.CanRead(it.Target))
        {
            Dlg.Info($"'{it.Name}' 폴더를 열 수 없습니다. 권한이 없거나 사용할 수 없는 폴더입니다.");
            return;
        }
        MoveTo(g, g.Inner(it.Target));
    }

    /// <summary>같은 그룹 안에서 화면을 옮긴다. 크게 보기는 유지하고, 다른 폴더에 묻던 이동·복사는 취소한다.</summary>
    void MoveTo(Group from, Group to)
    {
        if (_expandedGroup == from) _expandedGroup = to;
        _pending = null;
        RefreshFooter();
        ShowGroup(to);
    }

    /// <summary>
    /// 안쪽 폴더 제목을 눌러 실제 폴더 이름을 바꾼다. 같은 이름이 있으면 덮어쓰지 않고 "이름 (2)"로 바꾸며,
    /// 알림 줄에서 바로 되돌릴 수 있다. 보호된 폴더나 그룹·저장소가 걸린 폴더는 바꾸지 않는다.
    /// </summary>
    void RenameInner(Group g)
    {
        if (!g.IsInner) return;
        if (Ui.Busy != 0) { Dlg.Info("파일 작업이 끝난 뒤 다시 시도하십시오."); return; }
        if (IsMoving(g.Root)) return; // 알림은 IsMoving이 보여 준다
        var old = g.FolderPath;
        if (Launcher.IsProtectedFolder(old)) { Dlg.Info($"'{g.Name}'은(는) 보호된 폴더이므로 이름을 변경할 수 없습니다."); return; }
        if (GroupOut.HoldsGroups(Cfg, old)) { Dlg.Info($"'{g.Name}'은(는) 그룹으로 추가된 폴더이거나 안에 그룹이 있어 이름을 변경할 수 없습니다."); return; }
        var n = Dlg.Input("폴더 이름", g.Name)?.Trim();
        if (string.IsNullOrEmpty(n) || n == g.Name || Ui.Busy != 0 || _open != g) return;

        StopWatching(); // 보고 있는 폴더라 감시를 풀어야 이름을 바꿀 수 있다
        var r = FolderOps.RenameFolder(old, n);
        if (!r.Ok) { Dlg.Info($"폴더 이름을 변경할 수 없습니다.\n{r.Error}"); ShowGroup(g); return; }
        App.Undo.RenameFolder(old, r.Dest);
        RenameInOrder(g.Parent, old, r.Dest);
        var renamed = g.Parent.Inner(r.Dest);
        MoveTo(g, renamed);

        var newName = Path.GetFileName(r.Dest);
        // 새 이름은 제목에 보이므로 알림은 짧게 (긴 이름이면 잘린다)
        ShowToast(newName == n ? "폴더 이름을 변경했습니다." : "같은 이름이 있어 번호를 붙였습니다.", "실행 취소", () =>
        {
            if (Ui.Busy != 0) { Dlg.Info("파일 작업이 끝난 뒤 다시 시도하십시오."); return; }
            var now = _open;
            bool viewing = now != null && Storage.IsSameOrInside(now.FolderPath, r.Dest); // 그 폴더나 그 안을 보는 중
            if (viewing) StopWatching();
            var back = FolderOps.RenameFolder(r.Dest, Path.GetFileName(old));
            if (!back.Ok) { Dlg.Info($"되돌릴 수 없습니다.\n{back.Error}"); if (viewing) ShowGroup(now); return; }
            App.Undo.RenameFolder(r.Dest, back.Dest);
            RenameInOrder(renamed.Parent, r.Dest, back.Dest);
            if (viewing) MoveTo(now, renamed.Parent.Inner(back.Dest)); // 안쪽을 보고 있었으면 되돌린 폴더로 간다
            else if (now != null) ShowGroup(now);
        });
    }

    /// <summary>아이콘 순서(파일 이름으로 저장)에 있던 폴더 이름을 새 이름으로 바꾼다. 순서는 그룹 첫 화면에만 있다.</summary>
    static void RenameInOrder(Group parent, string oldPath, string newPath)
    {
        if (parent.IsInner || parent.ItemOrder is not { } order) return;
        int i = order.FindIndex(x => string.Equals(x, Path.GetFileName(oldPath), StringComparison.OrdinalIgnoreCase));
        if (i < 0) return;
        order[i] = Path.GetFileName(newPath);
        App.Save();
    }

    /// <summary>뒤로 가기: 안쪽 폴더면 한 단계 위로, 아니면 그룹 목록으로.</summary>
    void GoBack()
    {
        if (_open is { IsInner: true } g) MoveTo(g, g.Parent);
        else ShowHome();
    }

    static void OpenFolder(Group g)
    {
        if (g.IsDrive) { OpenDriveInExplorer(g.FolderPath); return; }
        if (Directory.Exists(g.FolderPath))
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + g.FolderPath + "\"") { UseShellExecute = true });
    }

    // ───────── 폴더 감시 ─────────
    void Watch(Group g)
    {
        if (g.IsDrive || ExternalDrives.IsOnExternal(g.FolderPath, App.Drives)) PollDrive(g);
        else if (_watcher == null || _watcher.Path != g.FolderPath) StartWatcher(g);
        _goneCheck ??= new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (s, e) => CheckGone(), Dispatcher);
    }

    /// <summary>
    /// 보고 있는 폴더 자체가 옮겨지거나 지워지면 감시로도, 빈 폴더를 읽는 것으로도 알 수 없다.
    /// 네트워크 폴더에서 기다리느라 화면이 멈추지 않게 뒤에서 확인한다.
    /// </summary>
    async void CheckGone()
    {
        if (_checkingGone || _open is not { IsFolder: true } now || !IsVisible || Ui.Busy != 0) return;
        _checkingGone = true;
        var path = now.FolderPath;
        bool exists;
        try { exists = await Task.Run(() => Directory.Exists(path)); }
        finally { _checkingGone = false; }
        if (!exists && !_closed && _open == now && Ui.Busy == 0) ShowGroup(now); // 안쪽 폴더는 한 단계 위로, 그룹은 다시 연결 화면으로
    }

    void StartWatcher(Group g)
    {
        StopWatching();
        try
        {
            _watcher = new FileSystemWatcher(g.FolderPath)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                EnableRaisingEvents = true,
            };
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            App.Log("폴더 감시 실패: " + e.Message);
            return;
        }
        void Changed(object s, FileSystemEventArgs e) => Dispatcher.BeginInvoke(new Action(ScheduleRefresh));
        _watcher.Created += Changed;
        _watcher.Deleted += Changed;
        _watcher.Renamed += (s, e) => Changed(s, e);
    }

    /// <summary>폴더 감시는 저장소를 열어 둔 채로 있어 안전 제거를 막으므로, 저장소는 잠깐씩 읽어서 바뀐 것을 찾는다.</summary>
    void PollDrive(Group g)
    {
        StopWatching();
        static string Contents(Group g) => string.Join("\n", FolderOps.List(g.FolderPath));
        var seen = Contents(g);
        _drivePoll = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (s, e) =>
        {
            if (_open != g || !IsVisible || Ui.Busy != 0 || _dragItemTile != null) return;
            if (Contents(g) != seen) ShowGroup(g); // 다시 그리면서 새 내용을 기억한다
        }, Dispatcher);
    }

    void StopWatching()
    {
        _drivePoll?.Stop();
        _drivePoll = null;
        _goneCheck?.Stop();
        _goneCheck = null;
        _watcher?.Dispose();
        _watcher = null;
        _refreshTimer?.Stop();
    }

    /// <summary>바뀐 것을 잠깐 모았다가 한 번만 다시 그린다.</summary>
    void ScheduleRefresh()
    {
        _refreshTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, (s, e) =>
        {
            _refreshTimer.Stop();
            if (_open is { IsFolder: true } g && IsVisible && _dragItemTile == null) ShowGroup(g); // 끄는 중이면 끝날 때 다시 그린다
        }, Dispatcher);
        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    // ───────── 파일 넣기 ─────────
    /// <summary>g 폴더에 넣는다. view는 이동·복사를 물을 화면이다(폴더 아이콘에 놓았으면 지금 화면, 없으면 g).</summary>
    void DropOnFolder(Group g, IDataObject data, Group view = null)
    {
        // 놓기 처리 안에서 오래 걸리면 끌어온 탐색기 창까지 멈추므로, 내용만 꺼내고 바로 끝낸다
        var paths = DroppedPaths(data);
        var sites = paths.Length == 0 ? Launcher.FromDrop(data).Where(i => i.Kind == "url").ToList() : new List<Item>();
        Dispatcher.BeginInvoke(new Action(() => HandleFolderDrop(g, paths, sites, view)));
    }

    void HandleFolderDrop(Group g, string[] paths, List<Item> sites, Group view = null)
    {
        if (!Directory.Exists(g.FolderPath) || IsMoving(g)) return;

        if (paths.Length > 0)
        {
            var toTransfer = new List<string>();
            var failed = new List<string>();
            bool mustAsk = false;
            foreach (var p in paths)
            {
                if (Directory.Exists(p) && Launcher.IsProtectedFolder(p))
                {
                    failed.Add($"{Path.GetFileName(p.TrimEnd('\\'))}: 보호된 폴더이므로 추가할 수 없습니다.");
                    continue;
                }
                var action = FolderOps.Classify(p, g.FolderPath, Launcher.Desktops);
                if (g.IsDrive || ExternalDrives.IsOnExternal(g.FolderPath, App.Drives) || ExternalDrives.IsOnExternal(p, App.Drives))
                {
                    // 기기를 빼면 바로 가기가 끊기므로 이동·복사를 묻는다. "묻지 않고 이동"은 일반 파일에 대한 선택이다
                    var changed = ExternalDrives.ActionWhenExternal(action);
                    mustAsk |= changed != action;
                    action = changed;
                }
                switch (action)
                {
                    case DropAction.Transfer: toTransfer.Add(p); break;
                    case DropAction.CopyAsIs:
                        var r = FolderOps.Transfer(p, g.FolderPath, TransferMode.Copy, null);
                        if (!r.Ok) failed.Add($"{Path.GetFileName(p)}: {r.Error}");
                        break;
                    case DropAction.Shortcut:
                        var lnk = Path.Combine(g.FolderPath, FolderOps.UniqueName(g.FolderPath, Path.GetFileNameWithoutExtension(p) + ".lnk"));
                        if (!Launcher.CreateShortcut(lnk, p)) failed.Add($"{Path.GetFileName(p)}: 바로 가기를 만들 수 없습니다.");
                        break;
                }
            }
            ReportFailures(failed);
            if (toTransfer.Count == 0) return;
            if (g.Root.MoveWithoutAsking && !mustAsk) { RunTransfer(g, toTransfer, TransferMode.Move); return; }
            _pending = toTransfer;
            _pendingTarget = g;
            _confirmCard = null; // 묻던 카드가 있으면 새 내용으로 바꾼다
            ShowGroup(view ?? g);
            return;
        }

        // 브라우저에서 끌어온 주소는 .url 파일로
        int added = 0;
        foreach (var it in sites)
        {
            var name = FolderOps.UniqueName(g.FolderPath, Exporter.SafeName(it.Name) + ".url");
            try { File.WriteAllText(Path.Combine(g.FolderPath, name), $"[InternetShortcut]\r\nURL={it.Target}\r\n"); added++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ReportFailures(new() { $"{name}: {e.Message}" }); }
        }
        // 폴더 아이콘에 놓았으면 지금 화면은 그대로이므로 들어간 곳을 알린다
        if (added > 0 && view != null && view != g) ShowToast($"사이트를 '{g.Name}' 폴더에 추가했습니다.", null, null);
    }

    FrameworkElement ConfirmCard(Group g)
    {
        var first = _pending[0];
        var question = _pending.Count == 1
            ? $"{Path.GetFileName(first.TrimEnd('\\'))}을(를) '{g.Name}' 폴더에 추가하시겠습니까?"
            : $"{_pending.Count}개 항목을 '{g.Name}' 폴더에 추가하시겠습니까?";

        var sp = new StackPanel { Margin = new Thickness(12) };
        var q = Ui.Label(question, 13, Ui.Text);
        q.TextWrapping = TextWrapping.Wrap;
        q.TextTrimming = TextTrimming.None;
        q.Margin = new Thickness(0, 0, 0, 4);
        sp.Children.Add(q);
        var from = Ui.Label("현재 위치:" + FolderOps.Trail(Path.GetDirectoryName(first.TrimEnd('\\')) ?? ""), 11, Ui.SubText);
        from.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(from);

        var always = new CheckBox
        {
            Content = Ui.Label("다음부터 묻지 않고 이동", 11, Ui.SubText),
            VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 0, 0),
        };
        void Do(TransferMode mode)
        {
            var list = _pending;
            _pending = null;
            if (always.IsChecked == true && mode == TransferMode.Move)
            {
                g.Root.MoveWithoutAsking = true; // 안쪽 폴더 화면은 저장되지 않으므로 그룹에 기록한다
                App.Save();
            }
            RunTransfer(g, list, mode);
        }

        var buttons = new UniformGrid { Columns = 3, Margin = new Thickness(-3, 0, -3, 0) };
        var move = Ui.Pill("이동", true, () => Do(TransferMode.Move));
        var copy = Ui.Pill("복사", false, () => Do(TransferMode.Copy));
        var cancel = Ui.Pill("취소", false, () => { _pending = null; RefreshFooter(); });
        foreach (var b in new[] { move, copy, cancel })
        {
            b.MinWidth = 0;
            b.Padding = new Thickness(0);
            b.Margin = new Thickness(3, 0, 3, 0);
            buttons.Children.Add(b);
        }
        sp.Children.Add(buttons);
        if (!g.IsDrive) sp.Children.Add(always); // 저장소는 매번 묻는다

        var card = new Border
        {
            CornerRadius = new CornerRadius(12), BorderBrush = Ui.Border, BorderThickness = new Thickness(1),
            Background = Ui.Faint, Margin = new Thickness(0, 12, 0, 0), Child = sp,
        };
        return card;
    }

    // ───────── 그룹 밖으로 내보내기 ─────────
    /// <summary>놓은 폴더를 찾아 이동·복사·취소를 묻는다.</summary>
    void AskDragOut(Group g, Item it, string path, IntPtr window, string windowClass, int x, int y)
    {
        var folder = Launcher.FolderAtPoint(window, windowClass, x, y);
        if (folder == null) { Dlg.Info("이 위치로는 내보낼 수 없습니다. 탐색기의 파일 목록이나 바탕화면에 놓으십시오."); return; }
        if (FolderOps.Classify(path, folder) == DropAction.Skip && Path.GetDirectoryName(path.TrimEnd('\\')) is { } here
            && string.Equals(here.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;

        // 프로그램 바로 가기·사이트는 임시 파일이라 이동해도 원본에 영향이 없다
        bool isDir = Directory.Exists(path);
        bool holdsGroups = isDir && GroupOut.HoldsGroups(Cfg, path); // 옮기면 그 그룹이 끊어진다
        bool canMove = !(isDir && Launcher.IsProtectedFolder(path)) && !holdsGroups;
        var options = canMove ? new[] { "취소", "복사", "이동" } : new[] { "취소", "복사" };
        var note = holdsGroups ? "\n\n그룹으로 추가된 폴더이거나 안에 그룹이 있어 이동할 수 없습니다."
                 : !canMove ? "\n\n보호된 폴더이므로 이동할 수 없습니다."
                 : g.IsFolder ? "" : "\n\n이동하면 그룹에서 제거됩니다.";
        var pick = Dlg.Choose("그룹 밖으로 내보내기", $"'{it.Name}'을(를) 다음 폴더로 내보내시겠습니까?\n{folder}{note}", options);
        if (pick <= 0) return;
        RunDragOut(g, it, path, folder, pick == 2 ? TransferMode.Move : TransferMode.Copy);
    }

    async void RunDragOut(Group g, Item it, string path, string folder, TransferMode mode)
    {
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        TransferResult r;
        try { r = await Task.Run(() => FolderOps.Transfer(path, folder, mode, null)); }
        finally { Ui.Busy--; }
        HideToast();
        if (!r.Ok) { ReportFailures(new() { $"{it.Name}: {r.Error}" }); return; }

        var name = Path.GetFileName(r.Dest);
        if (mode == TransferMode.Copy) ShowToast($"{name}을(를) 복사했습니다.", null, null);
        else
        {
            var entry = new UndoEntry(path, r.Dest, DateTime.Now) { Created = DragOut.IsTemp(path, App.DragTempDir) };
            int index = g.Items.IndexOf(it);
            if (index >= 0)
            {
                entry = entry with { GroupId = g.Id, ItemIndex = index, Item = it };
                g.Items.RemoveAt(index);
                App.Save();
            }
            App.Undo.Add(entry);
            var undone = new List<UndoEntry> { entry };
            ShowToast($"{name}을(를) 이동했습니다.", "실행 취소", () => UndoMoves(undone, () => { if (_open == g) ShowGroup(g); }));
        }
        if (_open == g) ShowGroup(g);
        if (r.Error.Length > 0) Dlg.Info($"{name}: {r.Error}");
    }

    /// <summary>이동·복사는 오래 걸릴 수 있어 화면이 멈추지 않게 뒤에서 처리한다.</summary>
    async void RunTransfer(Group g, List<string> paths, TransferMode mode)
    {
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        List<TransferResult> results;
        try
        {
            results = await Task.Run(() => paths.Select(p => mode == TransferMode.Move && Storage.IsOnDesktop(p, Launcher.Desktops)
                ? Storage.TransferFromDesktop(p, g.FolderPath)
                : FolderOps.Transfer(p, g.FolderPath, mode, null)).ToList());
        }
        finally { Ui.Busy--; }
        HideToast();

        var done = results.Where(r => r.Ok).ToList();
        if (done.Count > 0)
        {
            var what = done.Count == 1 ? Path.GetFileName(done[0].Dest) : $"{done.Count}개 항목";
            if (mode == TransferMode.Move)
            {
                // 권한이 없어 복사한 바로 가기는 되돌릴 이동이 아니다
                var entries = done.Where(r => r.Error != Storage.NoteCopiedInstead).Select(r => new UndoEntry(r.Source, r.Dest, DateTime.Now)).ToList();
                foreach (var e in entries) App.Undo.Add(e);
                ShowToast($"{what}을(를) 이동했습니다.", "실행 취소", () => UndoMoves(entries, () => { if (_open == g) ShowGroup(g); }));
            }
            else ShowToast($"{what}을(를) 복사했습니다.", null, null);
        }
        if (_open == g) ShowGroup(g);

        foreach (var w in done.Where(r => r.Error.Length > 0)) Dlg.Info($"{Path.GetFileName(w.Dest)}: {w.Error}");
        ReportFailures(results.Where(r => !r.Ok).Select(r => $"{Path.GetFileName(r.Source.TrimEnd('\\'))}: {r.Error}").ToList());
    }

    /// <summary>되돌리기: 파일을 원래 자리로, 그룹에서 빠진 항목은 그 그룹으로. refresh는 끝난 뒤 화면을 다시 그린다.</summary>
    async void UndoMoves(List<UndoEntry> entries, Action refresh)
    {
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        List<(UndoEntry Entry, TransferResult Result)> results;
        try { results = await Task.Run(() => entries.Select(e => (e, UndoOne(e))).ToList()); }
        finally { Ui.Busy--; }
        HideToast();

        var done = results.Where(r => r.Result.Ok).ToList();
        var withItem = done.Where(r => r.Entry.Item != null).ToList();
        var notRestored = withItem.Where(r => !UndoLog.RestoreItem(Cfg, r.Entry, r.Result.Dest)).ToList();
        var relinked = done.Where(r => r.Entry.RelinkGroupId != null).ToList();
        foreach (var r in relinked) UndoLog.RelinkGroup(Cfg, r.Entry, r.Result.Dest);
        if (withItem.Count > 0 || relinked.Count > 0) App.Save();
        if (!_closed) refresh();

        foreach (var w in done.Where(r => r.Result.Error.Length > 0)) Dlg.Info($"{Path.GetFileName(w.Entry.To)}: {w.Result.Error}");
        foreach (var n in notRestored) Dlg.Info($"{n.Entry.Item.Name}: 파일은 되돌렸으나 항목이 있던 그룹을 찾을 수 없어 그룹에 추가하지 못했습니다.");
        ReportFailures(results.Where(r => !r.Result.Ok).Select(r => $"{Path.GetFileName(r.Entry.To)}: {r.Result.Error}").ToList());
    }

    /// <summary>뒤에서 실행된다. 사이트·프로그램 바로 가기는 그룹이 없으면 파일을 지우지 않는다 (둘 다 잃지 않게).</summary>
    TransferResult UndoOne(UndoEntry e)
    {
        if (e.Created && e.Item != null && !UndoLog.HasGroup(Cfg, e)) return new TransferResult(e.To, "", false, "항목이 있던 그룹을 찾을 수 없습니다.");
        return App.Undo.Undo(e, p => Dispatcher.Invoke(() => Launcher.Recycle(p)));
    }

    static void ReportFailures(List<string> failed)
    {
        if (failed.Count > 0) Dlg.Info("다음 항목을 처리할 수 없습니다. 원본은 변경되지 않았습니다.\n\n" + string.Join("\n", failed));
    }

    // ───────── 알림 줄 ─────────
    void ShowToast(string text, string actionText, Action action, bool sticky = false)
    {
        HideToast();
        var row = new DockPanel { Margin = new Thickness(12, 0, 6, 0) };
        if (actionText != null)
        {
            var a = Ui.Label(actionText, 12, Ui.Text, FontWeights.Medium);
            a.HorizontalAlignment = HorizontalAlignment.Center;
            var btn = Ui.Button(a, 72, 32, 8, () => { HideToast(); action(); });
            DockPanel.SetDock(btn, Dock.Right);
            row.Children.Add(btn);
        }
        row.Children.Add(Ui.Label(text, 12, Ui.Text));

        _toast = new Border { Height = 40, CornerRadius = new CornerRadius(10), Background = Ui.Faint, Margin = new Thickness(0, 12, 0, 0), Child = row };
        if (!sticky)
        {
            _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(8), DispatcherPriority.Background, (s, e) => HideToast(), Dispatcher);
            _toastTimer.Start();
        }
        RefreshFooter();
    }

    void HideToast()
    {
        _toastTimer?.Stop();
        _toast = null;
        RefreshFooter();
    }

    /// <summary>확인 카드와 알림 줄은 스크롤 밖 아래쪽에 둔다. 항목이 많아도 항상 보인다.</summary>
    void RefreshFooter()
    {
        _footer.Children.Clear();
        if (_pending == null) _confirmCard = null;
        else if (_open is { IsFolder: true } g) _footer.Children.Add(_confirmCard ??= ConfirmCard(_pendingTarget ?? g));
        if (_toast != null) _footer.Children.Add(_toast);
        _footer.Visibility = _footer.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
