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
        if (!File.Exists(p.ConfigFile)) return new Config();
        try
        {
            var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(p.ConfigFile), Opt);
            return Normalize(c ?? new Config());
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            broken = true;
            Backup(p);
            return new Config();
        }
    }

    /// <summary>깨진 설정을 남겨 둔다. 이전 백업은 덮어쓰지 않는다.</summary>
    static void Backup(Paths p)
    {
        var target = p.ConfigFile + ".broken";
        if (File.Exists(target)) target += "-" + DateTime.Now.ToString("yyyyMMddHHmmssfff");
        try { File.Copy(p.ConfigFile, target, false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Save(Config c, Paths p)
    {
        Directory.CreateDirectory(p.Root);
        var tmp = p.ConfigFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(c, Opt));
        File.Move(tmp, p.ConfigFile, true);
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
        c.Groups = (c.Groups ?? new()).Where(g => g != null).ToList();
        foreach (var g in c.Groups)
        {
            g.Items = (g.Items ?? new()).Where(i => !string.IsNullOrWhiteSpace(i?.Target)).ToList();
            foreach (var i in g.Items) NormalizeItem(i);
            g.Name ??= "새 그룹";
            g.FolderPath ??= "";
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
