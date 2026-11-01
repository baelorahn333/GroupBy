using System.Text.Encodings.Web;
using System.Text.Json;

namespace GroupBy;

/// <summary>옮기기 한 건: From(원래 위치) → To(옮긴 위치)</summary>
public record UndoEntry(string From, string To, DateTime At);

/// <summary>최근 옮기기 기록(최대 30건, 최신이 앞). undo.json에 저장한다.</summary>
public class UndoLog
{
    public const int Max = 30;
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    readonly string _file;
    readonly List<UndoEntry> _entries;

    public IReadOnlyList<UndoEntry> Entries => _entries;

    public UndoLog(string file)
    {
        _file = file;
        try { _entries = JsonSerializer.Deserialize<List<UndoEntry>>(File.ReadAllText(file), Opt) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { _entries = new(); }
        _entries.RemoveAll(e => e is null);
    }

    public void Add(UndoEntry e)
    {
        _entries.Insert(0, e);
        if (_entries.Count > Max) _entries.RemoveRange(Max, _entries.Count - Max);
        Save();
    }

    /// <summary>To를 원래 폴더로 되돌린다. 원래 이름이 이미 있으면 번호를 붙인다.</summary>
    public TransferResult Undo(UndoEntry e)
    {
        var folder = Path.GetDirectoryName(e.From) ?? "";
        var r = FolderOps.TransferAs(e.To, folder, Path.GetFileName(e.From), TransferMode.Move);
        if (r.Ok)
        {
            _entries.Remove(e);
            Save();
        }
        return r;
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_entries, Opt));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
