using System.Text.Json;

namespace GroupBy;

/// <summary>ImS 설정(%AppData%\ImS\config.json)을 Group by 목록 그룹으로 바꾼다. ImS 파일은 읽기만 한다.</summary>
public static class ImsImport
{
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ImS", "config.json");

    static readonly string[] Kinds = { "app", "file", "folder", "url" };

    public static List<Group> Convert(string imsJson)
    {
        var result = new List<Group>();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(imsJson); }
        catch (JsonException) { return result; }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return result;

            if (root.TryGetProperty("Groups", out var groups) && groups.ValueKind == JsonValueKind.Array)
            {
                foreach (var g in groups.EnumerateArray())
                {
                    if (g.ValueKind != JsonValueKind.Object) continue;
                    var items = Items(g);
                    bool fav = g.TryGetProperty("IsFav", out var f) && f.ValueKind == JsonValueKind.True;
                    if (fav && items.Count == 0) continue;
                    var name = fav ? "즐겨찾기 사이트" : Str(g, "Name") ?? "새 그룹";
                    result.Add(new Group { Name = name, Items = items });
                }
            }

            var pinned = Items(root, "Pinned");
            if (pinned.Count > 0) result.Add(new Group { Name = "작업표시줄", Items = pinned });
        }
        return result;
    }

    static List<Item> Items(JsonElement owner, string prop = "Items")
    {
        var list = new List<Item>();
        if (!owner.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var i in arr.EnumerateArray())
        {
            if (i.ValueKind != JsonValueKind.Object) continue;
            var target = Str(i, "Target");
            if (string.IsNullOrWhiteSpace(target)) continue;
            var kind = Str(i, "Kind");
            list.Add(new Item
            {
                Name = Str(i, "Name") ?? Path.GetFileNameWithoutExtension(target),
                Target = target,
                Kind = Kinds.Contains(kind) ? kind! : "app",
                IconPath = Str(i, "IconPath") ?? "",
            });
        }
        return list;
    }

    static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
