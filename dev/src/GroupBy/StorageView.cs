using System.IO;

namespace GroupBy;

/// <summary>저장소: 고르기, 바탕화면 폴더를 저장소로 옮기기, 옛 목록 그룹을 폴더 그룹으로 바꾸기.</summary>
partial class GroupPanel
{
    static bool _convertAsked; // 이번 실행에서 이미 물었으면 다시 묻지 않는다
    static readonly HashSet<Group> _moving = new(); // 폴더를 옮기거나 변환하는 중인 그룹

    /// <summary>폴더를 옮기는 중인 그룹이면 알리고 true. 그동안 파일을 넣거나 지우지 않게 한다.</summary>
    static bool IsMoving(Group g)
    {
        if (!_moving.Contains(g.Root)) return false;
        Dlg.Info($"'{g.Root.Name}' 폴더를 옮기는 중입니다. 완료된 후 다시 시도하십시오.");
        return true;
    }

    /// <summary>저장소를 고른다. 취소하거나 쓸 수 없는 폴더면 null.</summary>
    string PickStorage()
    {
        if (PickFolder("저장소 폴더 선택") is not { } p) return null;
        if (Storage.CheckStorage(p, Launcher.Desktops, Cfg, App.P.Root) is { } why)
        {
            Dlg.Info(why);
            return null;
        }
        Cfg.StoragePath = p;
        App.Save();
        return p;
    }

    /// <summary>저장소 경로. 아직 없거나 사라졌으면 고르게 한다. 취소하면 null.</summary>
    string EnsureStorage()
    {
        if (Cfg.StoragePath.Length > 0 && Directory.Exists(Cfg.StoragePath)) return Cfg.StoragePath;
        Dlg.Info("저장소 폴더를 선택하십시오.\n그룹마다 이 폴더 안에 폴더가 만들어지며, 그룹에 넣은 파일이 보관됩니다.");
        return PickStorage();
    }

    /// <summary>옛 목록 그룹이 남아 있으면 저장소의 폴더 그룹으로 바꿀지 묻는다.</summary>
    void ConvertListGroupsIfAny()
    {
        var lists = Cfg.Groups.Where(g => !g.IsFolder).ToList();
        if (lists.Count == 0 || _convertAsked) return;
        _convertAsked = true;
        var names = string.Join(", ", lists.Select(g => g.Name));
        if (!Dlg.Confirm("그룹 변환", $"목록 그룹 {lists.Count}개를 저장소의 폴더 그룹으로 변환하시겠습니까?\n{names}\n\n"
            + "• 바탕화면 항목: 그룹 폴더로 이동합니다.\n• 다른 위치의 항목과 프로그램: 원본은 유지하고 바로 가기를 만듭니다.\n• 사이트: .url 파일을 만듭니다.", "변환")) return;
        if (EnsureStorage() is not { } storage) return;
        RunConvert(lists, storage);
    }

    /// <summary>그룹을 하나씩 변환하고 그때마다 저장한다. 중간에 끊겨도 끝난 그룹과 옮긴 파일 기록은 남는다.</summary>
    async void RunConvert(List<Group> lists, string storage)
    {
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        foreach (var g in lists) _moving.Add(g);
        var moved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<UndoEntry>();
        var notes = new List<string>();
        var desktops = Launcher.Desktops;
        try
        {
            foreach (var g in lists)
            {
                var items = g.Items.ToList();
                try
                {
                    var r = await Task.Run(() => Storage.ConvertItems(g.Name, items, storage, desktops, MakeShortcutOnUi, moved,
                        e => Dispatcher.Invoke(() => App.Undo.Add(e))));
                    Storage.Apply(g, r);
                    Storage.RelinkMoved(Cfg, moved);
                    App.Save();
                    entries.AddRange(r.Moved);
                    notes.AddRange(r.Failed);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    notes.Add($"{g.Name}: 변환하지 못했습니다. 그룹은 그대로 유지됩니다. ({e.Message})");
                }
            }
        }
        finally
        {
            Ui.Busy--;
            foreach (var g in lists) _moving.Remove(g);
        }
        HideToast();
        if (!_closed)
        {
            ShowHome();
            if (entries.Count > 0)
                ShowToast($"{entries.Count}개 항목을 이동했습니다.", "실행 취소", () => UndoMoves(entries, ShowHome));
        }
        if (notes.Count > 0) Dlg.Info("변환을 완료했습니다. 다음 항목을 확인하십시오.\n\n" + string.Join("\n", notes.Take(15)) + (notes.Count > 15 ? $"\n외 {notes.Count - 15}건" : ""));
    }

    /// <summary>바로 가기 만들기는 COM이라 화면 스레드에서 한다.</summary>
    bool MakeShortcutOnUi(string lnk, string target) => Dispatcher.Invoke(() => Launcher.CreateShortcut(lnk, target));

    /// <summary>폴더 그룹들의 폴더를 저장소로 옮기고 연결도 옮긴 곳으로 바꾼다. 한 번만 묻고, 한 번에 되돌린다.</summary>
    void MoveGroupsToStorage(List<Group> groups)
    {
        if (EnsureStorage() is not { } storage) return;
        var targets = groups.Where(g => Directory.Exists(g.FolderPath) && !Launcher.IsProtectedFolder(g.FolderPath)
            && !_moving.Contains(g)
            && !string.Equals(Path.GetDirectoryName(g.FolderPath.TrimEnd('\\'))?.TrimEnd('\\'), storage.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
            && !Storage.IsSameOrInside(storage, g.FolderPath)).ToList();
        if (targets.Count == 0) { Dlg.Info("저장소로 이동할 수 있는 폴더가 없습니다."); return; }

        var what = targets.Count == 1 ? $"'{targets[0].Name}' 폴더를" : $"폴더 {targets.Count}개를";
        var from = targets.Count == 1 ? targets[0].FolderPath + "\n→ " : "";
        if (Dlg.Confirm("저장소로 이동", $"{what} 저장소로 이동하시겠습니까?\n{from}{storage}", "이동")) RunMoveToStorage(targets, storage);
    }

    async void RunMoveToStorage(List<Group> targets, string storage)
    {
        StopWatching();
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        foreach (var g in targets) _moving.Add(g);
        var plan = targets.Select(g => (Group: g, Folder: g.FolderPath)).ToList();
        List<(Group Group, TransferResult Result)> results;
        try { results = await Task.Run(() => plan.Select(x => (x.Group, FolderOps.Transfer(x.Folder, storage, TransferMode.Move, null))).ToList()); }
        finally
        {
            Ui.Busy--;
            foreach (var g in targets) _moving.Remove(g);
        }
        HideToast();

        var entries = new List<UndoEntry>();
        foreach (var (g, r) in results.Where(x => x.Result.Ok))
        {
            g.FolderPath = r.Dest;
            g.OwnedFolder = r.Dest;
            var e = new UndoEntry(r.Source, r.Dest, DateTime.Now) { RelinkGroupId = g.Id };
            entries.Add(e);
            App.Undo.Add(e);
        }
        App.Save();
        if (!_closed)
        {
            ShowHome();
            if (entries.Count > 0)
            {
                var done = entries.Count == 1 ? $"{results.First(x => x.Result.Ok).Group.Name} 폴더를" : $"폴더 {entries.Count}개를";
                ShowToast($"{done} 이동했습니다.", "실행 취소", () => UndoMoves(entries, ShowHome));
            }
        }
        foreach (var (g, r) in results.Where(x => x.Result.Ok && x.Result.Error.Length > 0)) Dlg.Info($"{g.Name}: {r.Error}");
        ReportFailures(results.Where(x => !x.Result.Ok).Select(x => $"{x.Group.Name}: {x.Result.Error}").ToList());
    }
}
