namespace GroupBy.Tests;

public class FocusRuleTests
{
    [Theory]
    [InlineData("CabinetWClass", true)]     // 파일 탐색기
    [InlineData("Progman", true)]           // 바탕화면
    [InlineData("WorkerW", true)]           // 바탕화면
    [InlineData("Chrome_WidgetWin_1", false)]
    [InlineData("Notepad", false)]
    [InlineData("Shell_TrayWnd", false)]    // 작업표시줄을 누르면 닫혀야 아이콘으로 닫기가 된다
    [InlineData("", false)]
    [InlineData(null, false)]
    public void StaysOpenOver(string? windowClass, bool expected) =>
        Assert.Equal(expected, FocusRule.StaysOpenOver(windowClass));
}
