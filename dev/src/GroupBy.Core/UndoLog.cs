using System.Text.Encodings.Web;
using System.Text.Json;

namespace GroupBy;

/// <summary>옮기기 한 건: From(원래 위치) → To(옮긴 위치)</summary>
public record UndoEntry(string From, string To, DateTime At)
{
    /// <summary>목록 그룹에서 빠진 항목. 되돌릴 때 이 그룹의 이 자리로 돌려놓는다.</summary>
    public string? GroupId { get; init; }
    public int ItemIndex { get; init; }
    public Item? Item { get; init; }
    /// <summary>임시 파일에서 만든 사이트·프로그램 바로 가기. 돌아갈 원본이 없으므로 되돌릴 때 To를 휴지통으로 보낸다.</summary>
    public bool Created { get; init; }
    /// <summary>폴더 그룹의 폴더를 옮긴 것. 되돌리면 이 그룹도 돌아온 폴더에 잇는다.</summary>
    public string? RelinkGroupId { get; init; }
}

/// <summary>최근 옮기기 기록(최대 200건, 최신이 앞). undo.json에 저장한다.</summary>
public class UndoLog
{
    public const int Max = 200;
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    readonly string _file;
    readonly List<UndoEntry> _entries;

    /// <summary>지금 기록의 사본. 되돌리기는 뒤에서 실행되므로 목록을 그대로 내주지 않는다.</summary>
    public IReadOnlyList<UndoEntry> Entries { get { lock (_entries) return _entries.ToList(); } }

    public UndoLog(string file)
    {
        _file = file;
        try { _entries = JsonSerializer.Deserialize<List<UndoEntry>>(File.ReadAllText(file), Opt) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { _entries = new(); }
        _entries.RemoveAll(e => e is null);
    }

    public void Add(UndoEntry e)
    {
        lock (_entries)
        {
            _entries.Insert(0, e);
            if (_entries.Count > Max) _entries.RemoveRange(Max, _entries.Count - Max);
            Save();
        }
    }

    public static bool HasGroup(Config cfg, UndoEntry e) => cfg.Groups.Any(g => g.Id == e.GroupId && !g.IsFolder);

    /// <summary>빠졌던 항목을 그룹에 돌려놓는다. 파일이 다른 이름으로 돌아왔으면 그 파일을 가리키게 한다. 그룹이 없으면 false.</summary>
    public static bool RestoreItem(Config cfg, UndoEntry e, string? restoredPath)
    {
        var group = cfg.Groups.FirstOrDefault(g => g.Id == e.GroupId && !g.IsFolder);
        if (group == null || e.Item == null) return false;
        if (!e.Created && !string.IsNullOrEmpty(restoredPath)) e.Item.Target = restoredPath;
        group.Items.Insert(Math.Clamp(e.ItemIndex, 0, group.Items.Count), e.Item);
        return true;
    }

    /// <summary>되돌린 폴더에 그룹을 다시 잇는다. 그룹이 없으면 false.</summary>
    public static bool RelinkGroup(Config cfg, UndoEntry e, string path)
    {
        var group = cfg.Groups.FirstOrDefault(g => g.Id == e.RelinkGroupId);
        if (group == null) return false;
        group.FolderPath = path;
        return true;
    }

    /// <summary>To를 원래 폴더로 되돌린다. 원래 이름이 이미 있으면 번호를 붙인다. recycle은 파일을 휴지통으로 보내고 실패 이유를(성공하면 null) 돌려준다. 없으면 만든 파일을 지우지 않는다.</summary>
    public TransferResult Undo(UndoEntry e, Func<string, string?>? recycle = null)
    {
        var r = e.Created ? UndoCreated(e, recycle)
            : FolderOps.TransferAs(e.To, Path.GetDirectoryName(e.From) ?? "", Path.GetFileName(e.From), TransferMode.Move);
        if (r.Ok)
        {
            lock (_entries)
            {
                _entries.Remove(e);
                Save();
            }
        }
        return r;
    }

    /// <summary>폴더 이름이 바뀌면 그 안을 가리키는 기록도 새 경로로 고친다 (나중에 되돌릴 수 있게).</summary>
    public void RenameFolder(string from, string to)
    {
        string Follow(string path) => Storage.IsSameOrInside(path, from) ? to + path.Substring(from.TrimEnd('\\').Length) : path;
        lock (_entries)
        {
            for (int i = 0; i < _entries.Count; i++)
                _entries[i] = _entries[i] with { From = Follow(_entries[i].From), To = Follow(_entries[i].To) };
            Save();
        }
    }

    static TransferResult UndoCreated(UndoEntry e, Func<string, string?>? recycle)
    {
        var error = !File.Exists(e.To) ? null : recycle == null ? FolderOps.ErrDenied : recycle(e.To);
        return new TransferResult(e.To, "", error == null, error ?? "");
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var tmp = _file + ".tmp";
            Store.WriteDurably(tmp, JsonSerializer.Serialize(_entries, Opt));
            File.Move(tmp, _file, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
