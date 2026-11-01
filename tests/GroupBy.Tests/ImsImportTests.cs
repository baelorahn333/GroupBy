namespace GroupBy.Tests;

public class ImsImportTests
{
    [Fact]
    public void Convert_MapsGroupsPinnedAndFav()
    {
        var json = """
        {"Groups":[{"Name":"즐찾","IsFav":true,"Items":[{"Name":"메일","Target":"https://m.example.com","Kind":"url"}]},
                   {"Name":"업무","Items":[{"Name":"a","Target":"C:\\a.txt","Kind":"file"}]}],
         "Pinned":[{"Name":"크롬","Target":"C:\\c.exe","Kind":"app"}]}
        """;
        var g = ImsImport.Convert(json);
        Assert.Equal(new[] { "즐겨찾기 사이트", "업무", "작업표시줄" }, g.Select(x => x.Name));
        Assert.All(g, x => Assert.Equal("list", x.Kind));
        Assert.Equal("https://m.example.com", g[0].Items[0].Target);
        Assert.Equal("url", g[0].Items[0].Kind);
        Assert.Equal(@"C:\c.exe", g[2].Items[0].Target);
    }

    [Fact]
    public void Convert_GivesNewIds()
    {
        var g = ImsImport.Convert("""{"Groups":[{"Id":"same","Name":"x","Items":[]}]}""");
        Assert.NotEqual("same", g[0].Id);
    }

    [Fact]
    public void Convert_EmptyFavAndPinned_AreSkipped()
    {
        var g = ImsImport.Convert("""{"Groups":[{"Name":"즐찾","IsFav":true,"Items":[]}],"Pinned":[]}""");
        Assert.Empty(g);
    }

    [Fact]
    public void Convert_NullItems_GivesEmptyGroup()
    {
        var g = ImsImport.Convert("""{"Groups":[{"Name":"x","Items":null}]}""");
        Assert.Single(g);
        Assert.Empty(g[0].Items);
    }

    [Fact]
    public void Convert_UnknownItemKind_BecomesApp()
    {
        var g = ImsImport.Convert("""{"Groups":[{"Name":"x","Items":[{"Name":"a","Target":"C:\\a","Kind":"zzz"},null]}]}""");
        Assert.Single(g[0].Items);
        Assert.Equal("app", g[0].Items[0].Kind);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{"Groups":null}""")]
    public void Convert_Garbage_ReturnsEmpty(string json) => Assert.Empty(ImsImport.Convert(json));
}
