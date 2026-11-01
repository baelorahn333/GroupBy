namespace GroupBy.Tests;

public class StoreTests : IDisposable
{
    readonly TempDir _t = new();
    readonly Paths P;

    public StoreTests() { P = new Paths(_t.Path); P.EnsureDirs(); }
    public void Dispose() => _t.Dispose();

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var c = Store.Load(P);
        Assert.Equal(0.1, c.GlassAlpha);
        Assert.Equal("glass-sky", c.Skin);
        Assert.Empty(c.Groups);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var c = new Config();
        c.Groups.Add(new Group { Name = "영화", Kind = "folder", FolderPath = @"C:\영화" });
        Store.Save(c, P);
        var r = Store.Load(P);
        Assert.Equal("영화", r.Groups[0].Name);
        Assert.Equal("folder", r.Groups[0].Kind);
        Assert.Equal(@"C:\영화", r.Groups[0].FolderPath);
    }

    [Fact]
    public void Save_KeepsKoreanReadable()
    {
        var c = new Config();
        c.Groups.Add(new Group { Name = "영화" });
        Store.Save(c, P);
        Assert.Contains("영화", File.ReadAllText(P.ConfigFile));
    }

    [Fact]
    public void Load_BrokenJson_BacksUpAndReturnsDefaults()
    {
        File.WriteAllText(P.ConfigFile, "{ not json");
        var c = Store.Load(P);
        Assert.True(File.Exists(P.ConfigFile + ".broken"));
        Assert.Empty(c.Groups);
    }

    [Fact]
    public void Load_NullAndUnknownFields_Normalized()
    {
        File.WriteAllText(P.ConfigFile, """{"Groups":[{"Name":"a","Kind":"folder","Items":null},{"Name":"b","Kind":"weird"},null],"Extra":1,"GlassAlpha":5}""");
        var c = Store.Load(P);
        Assert.Equal(2, c.Groups.Count);
        Assert.Equal("list", c.Groups[0].Kind);
        Assert.Equal("list", c.Groups[1].Kind);
        Assert.NotNull(c.Groups[0].Items);
        Assert.Equal(0.1, c.GlassAlpha);
    }
}
