using Xunit;

namespace GroupBy.Tests;

/// <summary>사용자 지정 배열 입력(행,열)과 가로 한 줄의 최대 그룹 수.</summary>
public class GridOptionsTests
{
    [Theory]
    [InlineData("2,6", 6, 2)]      // 2행 6열
    [InlineData(" 3 , 4 ", 4, 3)]
    [InlineData("1,12", 12, 1)]
    [InlineData("30,1", 1, 30)]
    [InlineData("2，6", 6, 2)]     // 전각 쉼표
    public void Parse_RowsThenColumns(string text, int cols, int rows)
    {
        Assert.True(GridSize.TryParse(text, out var g));
        Assert.Equal(new GridSize(cols, rows), g);
    }

    [Theory]
    [InlineData("6x2")]   // 열x행 형식은 받지 않는다
    [InlineData("6X2")]
    [InlineData("6*2")]
    [InlineData("6×2")]
    [InlineData("6 2")]
    public void Parse_OnlyRowsCommaColumns(string text) => Assert.False(GridSize.TryParse(text, out _));

    [Theory]
    [InlineData("0,3")]
    [InlineData("3,0")]
    [InlineData("2,13")]  // 열은 12까지
    [InlineData("31,2")]  // 행은 30까지
    [InlineData("2,3,4")]
    [InlineData(",")]
    [InlineData("2x3,4")]
    public void Parse_Invalid(string text) => Assert.False(GridSize.TryParse(text, out _));

    [Theory]
    [InlineData(10, 5, 12, 5)]  // 설정한 수까지만
    [InlineData(3, 5, 12, 3)]   // 그룹이 적으면 그만큼만
    [InlineData(10, 8, 6, 6)]   // 화면에 들어가는 만큼만
    [InlineData(20, 0, 7, 7)]   // 0이면 화면에 맞게
    public void SingleRow_LimitsColumns(int groups, int limit, int screen, int expected)
    {
        var c = new Config { GroupGrid = GridSize.SingleRow, GroupSingleRowMax = limit };
        Assert.Equal(expected, c.GroupColumnsFor(groups, screen));
    }

    [Fact]
    public void Limit_IgnoredForOtherGrids()
    {
        var c = new Config { GroupGrid = new GridSize(4, 2), GroupSingleRowMax = 2 };
        Assert.Equal(4, c.GroupColumnsFor(10, 12));
    }

    [Theory]
    [InlineData("5", 5)]
    [InlineData(" 12 ", 12)]
    [InlineData("2", 2)]
    public void ParseLimit_Valid(string text, int expected)
    {
        Assert.True(GridSize.TryParseSingleRowMax(text, out var n));
        Assert.Equal(expected, n);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("13")]
    [InlineData("0")]
    [InlineData("abc")]
    [InlineData("")]
    public void ParseLimit_Invalid(string text) => Assert.False(GridSize.TryParseSingleRowMax(text, out _));

    [Theory]
    [InlineData(5, 5)]
    [InlineData(0, 0)]
    [InlineData(1, 0)]   // 범위 밖이면 화면에 맞게
    [InlineData(99, 0)]
    [InlineData(-3, 0)]
    public void Load_NormalizesLimit(int stored, int expected)
    {
        var dir = Path.Combine(Path.GetTempPath(), "GroupByTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var p = new Paths(dir);
            File.WriteAllText(p.ConfigFile, "{\"GroupSingleRowMax\":" + stored + "}");
            Assert.Equal(expected, Store.Load(p).GroupSingleRowMax);
        }
        finally { Directory.Delete(dir, true); }
    }
}
