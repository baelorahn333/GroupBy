using System.IO;

namespace GroupBy;

/// <summary>저장소: 고르기, 바탕화면 폴더를 저장소로 옮기기, 옛 목록 그룹을 폴더 그룹으로 바꾸기.</summary>
partial class GroupPanel
{
    static bool _convertAsked; // 이번 실행에서 이미 물었으면 다시 묻지 않는다

    /// <summary>저장소를 고른다. 취소하면 null.</summary>
    string PickStorage()
    {
        if (PickFolder("저장소 폴더 선택") is not { } p) return null;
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

    async void RunConvert(List<Group> lists, string storage)
    {
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        List<(Group Group, ConvertResult Result, string Error)> results;
        try
        {
            results = await Task.Run(() => lists.Select(g =>
            {
                try { return (g, Storage.Convert(g, storage, Launcher.Desktops, MakeShortcutOnUi), (string)null); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (g, (ConvertResult)null, e.Message); }
            }).ToList());
        }
        finally { Ui.Busy--; }
        HideToast();
        App.Save();
        foreach (var e in results.Where(r => r.Result != null).SelectMany(r => r.Result.Moved)) App.Undo.Add(e);
        if (!_closed) ShowHome();

        var failed = results.Where(r => r.Error != null).Select(r => $"{r.Group.Name}: {r.Error}")
            .Concat(results.Where(r => r.Result != null).SelectMany(r => r.Result.Failed)).ToList();
        if (failed.Count > 0)
            Dlg.Info("다음 항목은 변환하지 못했습니다. 원본은 변경되지 않았으며, 필요하면 그룹에 다시 넣으십시오.\n\n" + string.Join("\n", failed));
    }

    /// <summary>바로 가기 만들기는 COM이라 화면 스레드에서 한다.</summary>
    bool MakeShortcutOnUi(string lnk, string target) => Dispatcher.Invoke(() => Launcher.CreateShortcut(lnk, target));

    /// <summary>폴더 그룹의 폴더를 저장소로 옮기고 연결도 옮긴 곳으로 바꾼다.</summary>
    async void MoveGroupToStorage(Group g)
    {
        if (EnsureStorage() is not { } storage) return;
        var from = g.FolderPath;
        if (!Dlg.Confirm("저장소로 이동", $"'{g.Name}' 폴더를 저장소로 이동하시겠습니까?\n{from}\n→ {storage}", "이동")) return;

        StopWatching();
        ShowToast("처리 중입니다...", null, null, sticky: true);
        Ui.Busy++;
        TransferResult r;
        try { r = await Task.Run(() => FolderOps.Transfer(from, storage, TransferMode.Move, null)); }
        finally { Ui.Busy--; }
        HideToast();
        if (!r.Ok) { ReportFailures(new() { $"{g.Name}: {r.Error}" }); return; }

        g.FolderPath = r.Dest;
        App.Save();
        if (!_closed) ShowHome();
        ShowToast($"{g.Name} 폴더를 이동했습니다.", "실행 취소", async () =>
        {
            Ui.Busy++;
            TransferResult back;
            try { back = await Task.Run(() => FolderOps.Transfer(r.Dest, Path.GetDirectoryName(from), TransferMode.Move, null)); }
            finally { Ui.Busy--; }
            if (!back.Ok) { ReportFailures(new() { $"{g.Name}: {back.Error}" }); return; }
            g.FolderPath = back.Dest;
            App.Save();
            if (!_closed) ShowHome();
        });
        if (r.Error.Length > 0) Dlg.Info($"{g.Name}: {r.Error}");
    }
}
