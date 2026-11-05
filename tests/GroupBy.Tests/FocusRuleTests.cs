namespace GroupBy.Tests;

public class FocusRuleTests
{
    [Theory]
    [InlineData("CabinetWClass", true)]     // 파일 탐색기
    [InlineData("Progman", false)]          // 바탕화면을 누르면 닫는다
    [InlineData("WorkerW", false)]          // 바탕화면
    [InlineData("Chrome_WidgetWin_1", false)]
    [InlineData("Notepad", false)]
    [InlineData("Shell_TrayWnd", false)]    // 작업표시줄을 누르면 닫혀야 아이콘으로 닫기가 된다
    [InlineData("", false)]
    [InlineData(null, false)]
    public void StaysOpenOver(string? windowClass, bool expected) =>
        Assert.Equal(expected, FocusRule.StaysOpenOver(windowClass));

    [Theory]
    [InlineData("CabinetWClass", true)]
    [InlineData("Progman", true)]           // 바탕화면에 끌어다 놓으면 이동·복사를 묻는다
    [InlineData("WorkerW", true)]
    [InlineData("Chrome_WidgetWin_1", false)]
    [InlineData("Shell_TrayWnd", false)]
    [InlineData(null, false)]
    public void AsksOnDropOver(string? windowClass, bool expected) =>
        Assert.Equal(expected, FocusRule.AsksOnDropOver(windowClass));

    [Theory]
    [InlineData("Progman", true)]
    [InlineData("WorkerW", true)]
    [InlineData("CabinetWClass", false)]
    [InlineData("Chrome_WidgetWin_1", false)]
    [InlineData(null, false)]
    public void IsDesktop(string? windowClass, bool expected) =>
        Assert.Equal(expected, FocusRule.IsDesktop(windowClass));
}
