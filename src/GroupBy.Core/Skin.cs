using System.Globalization;
using System.Text.Json;

namespace GroupBy;

/// <summary>화면의 모든 색·모서리를 담은 묶음. 화면 코드는 여기서만 색을 가져온다.</summary>
public record Skin(
    string Name, string Tint, double Alpha, bool Blur,
    string Border, string Highlight, string Text, string SubText,
    double PanelRadius, double TileRadius);

public static class Skins
{
    /// <summary>기본 스킨 glass-sky (설계 5장)</summary>
    public static Skin Default { get; } = new(
        "유리 하늘색", "#A0BDDB", 0.1, true,
        "#38FFFFFF", "#4DFFFFFF", "#F8FAFC", "#E2E8F0",
        20, 22);

    /// <summary>스킨 파일을 읽는다. 잘못된 필드는 그 필드만 기본값으로 채운다.</summary>
    public static Skin Load(string file)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(File.ReadAllText(file)); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return Default; }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return Default;
            var r = doc.RootElement;
            var d = Default;
            return new Skin(
                Str(r, "Name") ?? d.Name,
                Color(r, "Tint") ?? d.Tint,
                Num(r, "Alpha", 0, 1) ?? d.Alpha,
                r.TryGetProperty("Blur", out var b) && b.ValueKind is JsonValueKind.True or JsonValueKind.False ? b.GetBoolean() : d.Blur,
                Color(r, "Border") ?? d.Border,
                Color(r, "Highlight") ?? d.Highlight,
                Color(r, "Text") ?? d.Text,
                Color(r, "SubText") ?? d.SubText,
                Num(r, "PanelRadius", 0, 64) ?? d.PanelRadius,
                Num(r, "TileRadius", 0, 64) ?? d.TileRadius);
        }
    }

    /// <summary>skins\{id}.json이 있으면 그 스킨, 없으면 기본 스킨.</summary>
    public static Skin Resolve(string id, Paths p)
    {
        var f = Path.Combine(p.SkinsDir, id + ".json");
        return File.Exists(f) ? Load(f) : Default;
    }

    /// <summary>#RRGGBB(불투명) 또는 #AARRGGBB를 ARGB 값으로.</summary>
    public static bool TryParseColor(string? s, out uint argb)
    {
        argb = 0;
        if (s is null || s.Length is not (7 or 9) || s[0] != '#') return false;
        if (!uint.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return false;
        argb = s.Length == 7 ? 0xFF000000 | v : v;
        return true;
    }

    static string? Str(JsonElement r, string name) =>
        r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static string? Color(JsonElement r, string name)
    {
        var s = Str(r, name);
        return TryParseColor(s, out _) ? s : null;
    }

    static double? Num(JsonElement r, string name, double min, double max) =>
        r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.GetDouble() is var n && n >= min && n <= max ? n : null;
}
