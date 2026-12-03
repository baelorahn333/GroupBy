using System.Text.Encodings.Web;
using System.Text.Json;

namespace GroupBy;

/// <summary>config.json 읽기/쓰기. 깨진 파일은 .broken으로 남기고 기본값으로 시작한다.</summary>
public static class Store
{
    static readonly JsonSerializerOptions Opt = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static Config Load(Paths p) => Load(p, out _);

    /// <param name="broken">설정 파일을 읽지 못해 기본값으로 시작했는지 (사용자에게 알려야 한다)</param>
    public static Config Load(Paths p, out bool broken)
    {
        broken = false;
        if (!File.Exists(p.ConfigFile))
        {
            if (ReadBackup(p) is not { } kept) return new Config(); // 처음 실행
            broken = true; // 설정이 사라졌다. 알리고 커버 정리를 건너뛴다
            return kept;
        }
        if (ReadWithRetry(p.ConfigFile) is { } text && Parse(text) is { } c) return Normalize(c);

        broken = true;
        if (!Backup(p)) lock (BackupLater) BackupLater.Add(p.ConfigFile); // 잠겨 있어 복사하지 못했으면 덮어쓰기 전에 남긴다
        return ReadBackup(p) ?? new Config();
    }

    /// <summary>백신이나 백업 프로그램이 잠깐 잠근 파일은 조금 뒤에 다시 읽는다. 끝내 못 읽으면 null.</summary>
    static string? ReadWithRetry(string file)
    {
        for (int i = 0; ; i++)
        {
            try { return File.ReadAllText(file); }
            catch (IOException) when (i < 4) { Thread.Sleep(100); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    static Config? Parse(string text)
    {
        try { return JsonSerializer.Deserialize<Config>(text, Opt); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { return null; }
    }

    /// <summary>직전 저장본. 없거나 깨졌으면 null.</summary>
    static Config? ReadBackup(Paths p)
    {
        var file = p.ConfigFile + ".bak";
        if (!File.Exists(file) || ReadWithRetry(file) is not { } text || Parse(text) is not { } c) return null;
        return Normalize(c);
    }

    /// <summary>깨진 설정을 남겨 둔다. 이전 백업은 덮어쓰지 않는다. 남겼으면 true.</summary>
    static bool Backup(Paths p)
    {
        var target = p.ConfigFile + ".broken";
        if (File.Exists(target)) target += "-" + DateTime.Now.ToString("yyyyMMddHHmmssfff");
        try { File.Copy(p.ConfigFile, target, false); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static readonly HashSet<string> BackupLater = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>임시 파일을 디스크까지 쓴 뒤 바꿔치운다. 정상이던 설정은 .bak으로 하나 남긴다.</summary>
    public static void Save(Config c, Paths p)
    {
        Directory.CreateDirectory(p.Root);
        lock (BackupLater)
        {
            if (BackupLater.Contains(p.ConfigFile))
            {
                if (File.Exists(p.ConfigFile) && !Backup(p)) throw new IOException("설정 파일을 보관할 수 없어 저장하지 않았습니다.");
                BackupLater.Remove(p.ConfigFile);
            }
        }
        var tmp = p.ConfigFile + ".tmp";
        WriteDurably(tmp, JsonSerializer.Serialize(c, Opt));
        KeepPrevious(p);
        File.Move(tmp, p.ConfigFile, true);
    }

    static void KeepPrevious(Paths p)
    {
        try
        {
            if (File.Exists(p.ConfigFile) && Parse(File.ReadAllText(p.ConfigFile)) != null) File.Copy(p.ConfigFile, p.ConfigFile + ".bak", true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // 저장 자체는 막지 않는다
    }

    /// <summary>전원이 꺼져도 내용이 비지 않게 디스크까지 쓴다.</summary>
    internal static void WriteDurably(string file, string text)
    {
        using var s = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
        var bytes = new System.Text.UTF8Encoding(false).GetBytes(text);
        s.Write(bytes);
        s.Flush(true);
    }

    static void NormalizeItem(Item i)
    {
        i.Name ??= Path.GetFileName(i.Target.TrimEnd((char)92));
        i.IconPath ??= "";
        if (i.Kind is "app" or "file" or "folder" or "url") return;
        i.Kind = i.Target.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? "url"
               : Path.GetExtension(i.Target).ToLowerInvariant() is ".exe" or ".lnk" or ".bat" or ".cmd" or ".msi" ? "app" : "file";
    }

    static Config Normalize(Config c)
    {
        var defaults = new Config();
        c.StoragePath ??= "";
        if (!GridSize.IsSingleRowMax(c.GroupSingleRowMax)) c.GroupSingleRowMax = 0;
        if (!GridSize.IsSingleRowMax(c.ItemSingleRowMax)) c.ItemSingleRowMax = 0;
        if (c.PanelCenterX is { } x && !double.IsFinite(x)) c.PanelCenterX = null;
        c.PinnedDrives = (c.PinnedDrives ?? new()).Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
        c.Groups = (c.Groups ?? new()).Where(g => g != null).ToList();
        foreach (var g in c.Groups)
        {
            g.Items = (g.Items ?? new()).Where(i => !string.IsNullOrWhiteSpace(i?.Target)).ToList();
            foreach (var i in g.Items) NormalizeItem(i);
            g.Name ??= "새 그룹";
            g.FolderPath ??= "";
            g.ItemOrder = g.ItemOrder?.Where(n => !string.IsNullOrEmpty(n)).ToList();
            if (g.PreviewGrid is not { IsValid: true, IsSingleRow: false, Columns: <= GridSize.MaxPreview, Rows: <= GridSize.MaxPreview }) g.PreviewGrid = null;
            if (string.IsNullOrEmpty(g.Id)) g.Id = Guid.NewGuid().ToString("N");
            if (g.Kind != "list" && g.Kind != "folder") g.Kind = "list";
            if (g.Kind == "folder" && string.IsNullOrWhiteSpace(g.FolderPath)) g.Kind = "list";
        }
        if (string.IsNullOrWhiteSpace(c.Skin)) c.Skin = defaults.Skin;
        if (c.GroupGrid is not { IsValid: true }) c.GroupGrid = defaults.GroupGrid;
        if (c.ItemGrid is not { IsValid: true }) c.ItemGrid = defaults.ItemGrid;
        if (c.PreviewGrid is not { IsValid: true, IsSingleRow: false, Columns: <= GridSize.MaxPreview, Rows: <= GridSize.MaxPreview }) c.PreviewGrid = defaults.PreviewGrid;
        return c;
    }
}
