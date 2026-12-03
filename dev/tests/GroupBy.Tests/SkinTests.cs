namespace GroupBy.Tests;

public class SkinTests : IDisposable
{
    readonly TempDir _t = new();
    string F => Path.Combine(_t.Path, "s.json");
    public void Dispose() => _t.Dispose();

    [Fact]
    public void Default_IsGlassSky()
    {
        var s = Skins.Default;
        Assert.Equal("#A0BDDB", s.Tint);
        Assert.Equal(0.1, s.Alpha);
        Assert.True(s.Blur);
        Assert.Equal("#38FFFFFF", s.Border);
        Assert.Equal("#4DFFFFFF", s.Highlight);
        Assert.Equal("#F8FAFC", s.Text);
        Assert.Equal("#E2E8F0", s.SubText);
        Assert.Equal(20, s.PanelRadius);
        Assert.Equal(22, s.TileRadius);
    }

    [Theory]
    [InlineData("#A0BDDB", 0xFFA0BDDBu)]
    [InlineData("#38FFFFFF", 0x38FFFFFFu)]
    [InlineData("#a0bddb", 0xFFA0BDDBu)]
    public void TryParseColor_Valid(string s, uint v)
    {
        Assert.True(Skins.TryParseColor(s, out var a));
        Assert.Equal(v, a);
    }

    [Theory]
    [InlineData("blue")]
    [InlineData("#12345")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("#GGGGGG")]
    public void TryParseColor_Invalid(string? s) => Assert.False(Skins.TryParseColor(s, out _));

    [Fact]
    public void Load_InvalidFields_FallBackPerField()
    {
        File.WriteAllText(F, """{"Name":"x","Tint":"nope","Alpha":3,"Text":"#000000","PanelRadius":500}""");
        var s = Skins.Load(F);
        Assert.Equal("x", s.Name);
        Assert.Equal("#A0BDDB", s.Tint);
        Assert.Equal(0.1, s.Alpha);
        Assert.Equal("#000000", s.Text);
        Assert.Equal(20, s.PanelRadius);
    }

    [Fact]
    public void Load_MissingOrGarbageFile_ReturnsDefault()
    {
        Assert.Equal(Skins.Default, Skins.Load(F));
        File.WriteAllText(F, "garbage");
        Assert.Equal(Skins.Default, Skins.Load(F));
    }

    [Fact]
    public void Resolve_UsesSkinFileWhenPresent()
    {
        var p = new Paths(_t.Path); p.EnsureDirs();
        File.WriteAllText(Path.Combine(p.SkinsDir, "dark.json"), """{"Name":"어두운 유리","Tint":"#111827"}""");
        Assert.Equal("#111827", Skins.Resolve("dark", p).Tint);
        Assert.Equal(Skins.Default, Skins.Resolve("none", p));
    }
}

public class TaskbarSkinTests
{
    [Fact]
    public void Dark_MatchesDarkTaskbar()
    {
        var s = Skins.ForTaskbar(lightTheme: false, accentRgb: null);
        Assert.Equal("#212121", s.Tint);
        Assert.Equal(1, s.Alpha);
        Assert.False(s.Blur);
        Assert.True(Skins.IsDark(s.Tint));
        Assert.False(Skins.IsDark(s.Text));
    }

    [Fact]
    public void Light_MatchesLightTaskbar_WithDarkText()
    {
        var s = Skins.ForTaskbar(lightTheme: true, accentRgb: null);
        Assert.Equal("#F3F3F3", s.Tint);
        Assert.True(Skins.IsDark(s.Text));
    }

    [Theory]
    [InlineData(0x0F4C81u, "#0F4C81", false)] // 어두운 강조색 → 밝은 글자
    [InlineData(0xFFD966u, "#FFD966", true)]  // 밝은 강조색 → 어두운 글자
    public void Accent_UsesAccentColor_WithReadableText(uint rgb, string tint, bool darkText)
    {
        var s = Skins.ForTaskbar(lightTheme: false, accentRgb: rgb);
        Assert.Equal(tint, s.Tint);
        Assert.Equal(darkText, Skins.IsDark(s.Text));
    }
}
