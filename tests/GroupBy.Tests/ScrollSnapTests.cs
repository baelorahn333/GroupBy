using Xunit;

namespace GroupBy.Tests;

/// <summary>스크롤바를 끌어도 행이 잘려 보이지 않게 한 행 단위로 맞춘다.</summary>
public class ScrollSnapTests
{
    [Theory]
    [InlineData(0, 100, 300, 0)]
    [InlineData(49, 100, 300, 0)]
    [InlineData(51, 100, 300, 100)]
    [InlineData(149, 100, 300, 100)]
    [InlineData(151, 100, 300, 200)]
    [InlineData(300, 100, 300, 300)]
    [InlineData(999, 100, 300, 300)] // 끝을 넘지 않는다
    [InlineData(-5, 100, 300, 0)]
    public void Snap_ToWholeRows(double value, double step, double max, double expected) =>
        Assert.Equal(expected, PanelLayout.SnapToRow(value, step, max));

    [Fact]
    public void Snap_LastRowAlwaysReachable_WhenMaxIsNotAMultiple() =>
        Assert.Equal(250, PanelLayout.SnapToRow(240, 100, 250));

    [Fact]
    public void Snap_NoRowStep_KeepsValue() =>
        Assert.Equal(37, PanelLayout.SnapToRow(37, 0, 300));
}
