namespace GroupBy;

/// <summary>Moved는 되돌릴 수 있게 기록할 이동, Failed는 사용자에게 보여 줄 실패 내용이다.</summary>
public record ConvertResult(List<UndoEntry> Moved, List<string> Failed);

/// <summary>저장소: 그룹마다 사용자가 고른 폴더 안에 진짜 폴더를 둔다.</summary>
public static class Storage
{
    /// <summary>새 그룹의 폴더 위치. 저장소\그룹 이름 (이미 있으면 번호를 붙인다)</summary>
    public static string NewGroupPath(string storage, string groupName) =>
        Path.Combine(storage, FolderOps.UniqueName(storage, Exporter.SafeName(groupName)));

    /// <summary>바탕화면 바로 아래 항목인가</summary>
    public static bool IsOnDesktop(string path, IEnumerable<string> desktops)
    {
        var parent = Path.GetDirectoryName(path.TrimEnd('\\'))?.TrimEnd('\\');
        return parent != null && desktops.Any(d => string.Equals(d.TrimEnd('\\'), parent, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 옛 목록 그룹을 저장소의 폴더 그룹으로 바꾼다. 바탕화면 항목은 옮기고, 다른 위치의 항목과 프로그램 본체는
    /// 그 자리에 두고 바로 가기만 만든다. makeShortcut(바로 가기 경로, 대상)은 실패하면 false.
    /// </summary>
    public static ConvertResult Convert(Group g, string storage, IEnumerable<string> desktops, Func<string, string, bool> makeShortcut)
    {
        var moved = new List<UndoEntry>();
        var failed = new List<string>();
        Directory.CreateDirectory(storage);
        var folder = NewGroupPath(storage, g.Name);
        Directory.CreateDirectory(folder);

        foreach (var it in g.Items)
        {
            var error = AddToFolder(it, folder, desktops, makeShortcut, moved);
            if (error != null) failed.Add($"{it.Name}: {error}");
        }
        g.Kind = "folder";
        g.FolderPath = folder;
        g.Items.Clear();
        return new ConvertResult(moved, failed);
    }

    /// <summary>항목 하나를 폴더에 넣는다. 실패하면 이유를, 성공하면 null을 돌려준다.</summary>
    static string? AddToFolder(Item it, string folder, IEnumerable<string> desktops, Func<string, string, bool> makeShortcut, List<UndoEntry> moved)
    {
        try
        {
            if (it.Kind == "url")
            {
                Exporter.WriteUrlFile(it, folder);
                return null;
            }
            if (!File.Exists(it.Target) && !Directory.Exists(it.Target)) return FolderOps.ErrMissing;

            var action = FolderOps.Classify(it.Target, folder, desktops);
            if (action == DropAction.Transfer && Storage.IsOnDesktop(it.Target, desktops))
            {
                var r = FolderOps.Transfer(it.Target, folder, TransferMode.Move, null);
                if (!r.Ok) return r.Error;
                moved.Add(new UndoEntry(r.Source, r.Dest, DateTime.Now));
                return r.Error.Length > 0 ? r.Error : null;
            }
            if (action == DropAction.CopyAsIs)
            {
                var r = FolderOps.Transfer(it.Target, folder, TransferMode.Copy, null);
                return r.Ok ? null : r.Error;
            }
            var lnkName = Exporter.SafeName(it.Kind == "app" ? it.Name : Path.GetFileName(it.Target.TrimEnd('\\'))) + ".lnk";
            return makeShortcut(Path.Combine(folder, FolderOps.UniqueName(folder, lnkName)), it.Target) ? null : "바로 가기를 만들 수 없습니다.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e is UnauthorizedAccessException ? FolderOps.ErrDenied : e.Message;
        }
    }
}
