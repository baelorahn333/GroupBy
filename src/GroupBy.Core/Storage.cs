namespace GroupBy;

/// <summary>Moved는 되돌릴 수 있게 기록할 이동, Failed는 사용자에게 보여 줄 내용이다.</summary>
public record ConvertResult(string Folder, List<UndoEntry> Moved, List<string> Failed);

/// <summary>그룹 이름을 바꿀 때 폴더 처리: 그대로 둔다 / 묻는다 / 함께 바꾼다</summary>
public enum FolderRename { Keep, Ask, Automatic }

/// <summary>저장소: 그룹마다 사용자가 고른 폴더 안에 진짜 폴더를 둔다.</summary>
public static class Storage
{
    /// <summary>변환하지 못한 항목의 이름과 주소를 남기는 파일. 항목을 잃어버리지 않게 한다.</summary>
    public const string FailedListName = "변환하지 못한 항목.txt";
    public const string NoteCopiedInstead = "권한이 없어 복사했습니다. 바탕화면의 원본은 그대로 있습니다.";

    /// <summary>새 그룹의 폴더 위치. 저장소\그룹 이름 (이미 있으면 번호를 붙인다)</summary>
    public static string NewGroupPath(string storage, string groupName) =>
        Path.Combine(storage, FolderOps.UniqueName(storage, Exporter.SafeName(groupName)));

    /// <summary>바탕화면 바로 아래 항목인가</summary>
    public static bool IsOnDesktop(string path, IEnumerable<string> desktops)
    {
        var parent = Path.GetDirectoryName(path.TrimEnd('\\'))?.TrimEnd('\\');
        return parent != null && desktops.Any(d => string.Equals(d.TrimEnd('\\'), parent, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>저장소로 쓸 수 없는 폴더면 이유를, 쓸 수 있으면 null을 돌려준다.</summary>
    public static string? CheckStorage(string path, IEnumerable<string> desktops, Config cfg, string appFolder)
    {
        if (desktops.Any(d => IsSameOrInside(path, d))) return "바탕화면은 저장소로 사용할 수 없습니다. 그룹 폴더가 바탕화면에 나타납니다.";
        var root = Path.GetPathRoot(path) ?? "";
        if (new[] { "Windows", "Program Files", "Program Files (x86)", "ProgramData" }.Any(s => IsSameOrInside(path, root + s)))
            return "시스템 폴더는 저장소로 사용할 수 없습니다.";
        if (IsSameOrInside(path, appFolder)) return "GroupBy 설정 폴더는 저장소로 사용할 수 없습니다.";
        if (cfg.Groups.Any(g => g.IsFolder && IsSameOrInside(path, g.FolderPath))) return "그룹 폴더 안은 저장소로 사용할 수 없습니다.";
        return null;
    }

    /// <summary>path가 folder 자신이거나 그 안쪽인가</summary>
    public static bool IsSameOrInside(string path, string folder)
    {
        var p = path.TrimEnd('\\') + "\\";
        var f = folder.TrimEnd('\\') + "\\";
        return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 바탕화면 항목을 옮긴다. 공용 바탕화면처럼 권한이 없으면 바로 가기는 복사해서 그룹에 넣는다
    /// (바로 가기는 복사해도 잃는 것이 없다). 복사했는지는 원본이 남아 있는지로 안다.
    /// </summary>
    public static TransferResult TransferFromDesktop(string source, string folder)
    {
        var r = FolderOps.Transfer(source, folder, TransferMode.Move, null);
        if (r.Ok || r.Error != FolderOps.ErrDenied || Path.GetExtension(source).ToLowerInvariant() is not (".lnk" or ".url")) return r;
        var copied = FolderOps.Transfer(source, folder, TransferMode.Copy, null);
        return copied.Ok ? copied with { Error = NoteCopiedInstead } : r;
    }

    /// <summary>옛 목록 그룹 하나를 폴더 그룹으로 바꾼다.</summary>
    public static ConvertResult Convert(Group g, string storage, IEnumerable<string> desktops, Func<string, string, bool> makeShortcut)
    {
        var r = ConvertItems(g.Name, g.Items.ToList(), storage, desktops, makeShortcut, new(StringComparer.OrdinalIgnoreCase));
        Apply(g, r);
        return r;
    }

    /// <summary>
    /// 항목들을 저장소의 새 폴더에 넣는다. 그룹은 건드리지 않으므로 뒤에서 실행해도 된다 (끝나면 Apply).
    /// 바탕화면 항목은 옮기고, 다른 위치의 항목과 프로그램 본체는 그 자리에 두고 바로 가기만 만든다.
    /// makeShortcut(바로 가기 경로, 대상)은 실패하면 false. moved는 여러 그룹에 걸쳐 옮긴 위치를 기억한다.
    /// onMoved는 옮길 때마다 불러서, 중간에 끊겨도 되돌릴 수 있게 한다.
    /// </summary>
    public static ConvertResult ConvertItems(string groupName, IReadOnlyList<Item> items, string storage, IEnumerable<string> desktops,
        Func<string, string, bool> makeShortcut, Dictionary<string, string> moved, Action<UndoEntry>? onMoved = null)
    {
        var entries = new List<UndoEntry>();
        var failed = new List<string>();
        var record = new List<string>();
        Directory.CreateDirectory(storage);
        var folder = NewGroupPath(storage, groupName);
        Directory.CreateDirectory(folder);

        foreach (var it in items)
        {
            var (note, kept) = AddToFolder(it, folder, desktops, makeShortcut, moved, e => { entries.Add(e); onMoved?.Invoke(e); });
            if (note != null) failed.Add($"{it.Name}: {note}");
            if (!kept) record.Add($"{it.Name}\t{it.Target}");
        }
        if (record.Count > 0) WriteRecord(folder, record, failed);
        return new ConvertResult(folder, entries, failed);
    }

    /// <summary>그룹 이름을 바꿀 때 폴더를 어떻게 할지. isProtected는 시스템·특수 폴더 여부다.</summary>
    public static FolderRename RenamePolicy(Config cfg, Group g, bool isProtected)
    {
        if (isProtected || GroupOut.ContainsOthers(cfg, g)) return FolderRename.Keep;
        bool made = g.OwnedFolder != null && string.Equals(g.OwnedFolder.TrimEnd('\\'), g.FolderPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        bool inStorage = cfg.StoragePath.Length > 0 && IsSameOrInside(g.FolderPath, cfg.StoragePath);
        return made && inStorage ? FolderRename.Automatic : FolderRename.Ask;
    }

    /// <summary>변환 결과를 그룹에 적용한다. 화면 스레드에서 부른다.</summary>
    public static void Apply(Group g, ConvertResult r)
    {
        g.Kind = "folder";
        g.FolderPath = r.Folder;
        g.OwnedFolder = r.Folder;
        g.Items.Clear();
    }

    /// <summary>옮겨진 파일이나 폴더 안쪽 항목의 새 위치. 옮겨지지 않았으면 null.</summary>
    public static string? Resolve(string path, IReadOnlyDictionary<string, string> moved)
    {
        foreach (var (from, to) in moved)
            if (IsSameOrInside(path, from))
                return to + path.TrimEnd('\\').Substring(from.TrimEnd('\\').Length);
        return null;
    }

    /// <summary>옮겨진 폴더에 연결된 폴더 그룹을 새 위치로 잇는다.</summary>
    public static void RelinkMoved(Config cfg, IReadOnlyDictionary<string, string> moved)
    {
        foreach (var g in cfg.Groups.Where(g => g.IsFolder))
            if (Resolve(g.FolderPath, moved) is { } now) g.FolderPath = now;
    }

    /// <summary>항목 하나를 폴더에 넣는다. Note는 알릴 내용, Kept는 폴더에 무언가 남겼는지.</summary>
    static (string? Note, bool Kept) AddToFolder(Item it, string folder, IEnumerable<string> desktops, Func<string, string, bool> makeShortcut,
        Dictionary<string, string> moved, Action<UndoEntry> onMoved)
    {
        try
        {
            if (it.Kind == "url")
            {
                Exporter.WriteUrlFile(it, folder);
                return (null, true);
            }

            // 다른 그룹이 먼저 옮겼으면 새 위치로 바로 가기를 만든다
            if (Resolve(it.Target, moved) is { } movedTo) return Shortcut(it, movedTo, folder, makeShortcut, null);

            bool exists = File.Exists(it.Target) || Directory.Exists(it.Target);
            if (!exists) return Shortcut(it, it.Target, folder, makeShortcut, "원본을 찾을 수 없어 바로 가기만 만들었습니다.");

            var action = FolderOps.Classify(it.Target, folder, desktops);
            if (action == DropAction.Transfer && IsOnDesktop(it.Target, desktops))
            {
                var r = TransferFromDesktop(it.Target, folder);
                if (!r.Ok) return Shortcut(it, it.Target, folder, makeShortcut, $"이동하지 못해 바로 가기를 만들었습니다. ({r.Error})");
                if ((!File.Exists(r.Source) && !Directory.Exists(r.Source)) || r.Error == FolderOps.WarnSourceLeft)
                {
                    moved[r.Source] = r.Dest;
                    onMoved(new UndoEntry(r.Source, r.Dest, DateTime.Now));
                }
                return (r.Error.Length > 0 ? r.Error : null, true);
            }
            if (action == DropAction.CopyAsIs)
            {
                var r = FolderOps.Transfer(it.Target, folder, TransferMode.Copy, null);
                return r.Ok ? (null, true) : Shortcut(it, it.Target, folder, makeShortcut, $"복사하지 못해 바로 가기를 만들었습니다. ({r.Error})");
            }
            return Shortcut(it, it.Target, folder, makeShortcut, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (e is UnauthorizedAccessException ? FolderOps.ErrDenied : e.Message, false);
        }
    }

    static (string? Note, bool Kept) Shortcut(Item it, string target, string folder, Func<string, string, bool> makeShortcut, string? note)
    {
        var name = Exporter.SafeName(it.Kind == "app" ? it.Name : Path.GetFileName(target.TrimEnd('\\'))) + ".lnk";
        return makeShortcut(Path.Combine(folder, FolderOps.UniqueName(folder, name)), target)
            ? (note, true)
            : ($"바로 가기를 만들 수 없습니다. 주소는 '{FailedListName}'에 남겼습니다.", false);
    }

    static void WriteRecord(string folder, List<string> record, List<string> failed)
    {
        try { File.WriteAllLines(Path.Combine(folder, FailedListName), record, new System.Text.UTF8Encoding(true)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            failed.AddRange(record); // 파일로 남길 수 없으면 알림에라도 주소를 보여 준다
        }
    }
}
