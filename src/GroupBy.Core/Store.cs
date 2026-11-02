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

    public static Config Load(Paths p)
    {
        if (!File.Exists(p.ConfigFile)) return new Config();
        try
        {
            var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(p.ConfigFile), Opt);
            return Normalize(c ?? new Config());
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            try { File.Copy(p.ConfigFile, p.ConfigFile + ".broken", true); } catch (IOException) { }
            return new Config();
        }
    }

    public static void Save(Config c, Paths p)
    {
        Directory.CreateDirectory(p.Root);
        var tmp = p.ConfigFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(c, Opt));
        File.Move(tmp, p.ConfigFile, true);
    }

    static Config Normalize(Config c)
    {
        var defaults = new Config();
        c.Groups = (c.Groups ?? new()).Where(g => g != null).ToList();
        foreach (var g in c.Groups)
        {
            g.Items = (g.Items ?? new()).Where(i => i != null).ToList();
            g.Name ??= "새 그룹";
            g.FolderPath ??= "";
            if (string.IsNullOrEmpty(g.Id)) g.Id = Guid.NewGuid().ToString("N");
            if (g.Kind != "list" && g.Kind != "folder") g.Kind = "list";
            if (g.Kind == "folder" && string.IsNullOrWhiteSpace(g.FolderPath)) g.Kind = "list";
        }
        if (string.IsNullOrWhiteSpace(c.Skin)) c.Skin = defaults.Skin;
        c.PanelWidth = double.IsNaN(c.PanelWidth) ? defaults.PanelWidth : Math.Clamp(c.PanelWidth, PanelLayout.MinWidth, PanelLayout.MaxWidth);
        c.PanelPadding = double.IsNaN(c.PanelPadding) ? defaults.PanelPadding : Math.Clamp(c.PanelPadding, PanelLayout.MinPadding, PanelLayout.MaxPadding);
        return c;
    }
}
