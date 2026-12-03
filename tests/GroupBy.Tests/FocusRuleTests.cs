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
    [InlineData("Progman", 1, true)]        // 바탕화면 아이콘을 누르면 열어 둔다 (끌어오려는 중)
    [InlineData("WorkerW", 3, true)]
    [InlineData("Progman", 0, false)]       // 빈 곳을 누르면 선택이 풀려 닫힌다
    [InlineData("Progman", -1, false)]      // 선택을 알 수 없으면 예전처럼 닫는다
    [InlineData("CabinetWClass", 0, true)]
    [InlineData("Chrome_WidgetWin_1", 2, false)] // 바탕화면이 아닌 곳의 선택은 상관없다
    public void StaysOpenOver_DesktopSelection(string windowClass, int selected, bool expected) =>
        Assert.Equal(expected, FocusRule.StaysOpenOver(windowClass, selected));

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
