namespace GroupBy;

/// <summary>패널 밖의 창에 따라 패널을 닫을지, 끌어다 놓을 때 어떻게 할지 정한다.</summary>
public static class FocusRule
{
    /// <summary>바탕화면</summary>
    public static bool IsDesktop(string? windowClass) => windowClass is "Progman" or "WorkerW";

    /// <summary>파일 탐색기를 눌러도 패널을 닫지 않는다. 파일을 끌어오는 곳이다. 바탕화면을 누르면 다른 프로그램처럼 닫는다.</summary>
    public static bool StaysOpenOver(string? windowClass) => windowClass is "CabinetWClass";

    /// <summary>파일 탐색기와 바탕화면에 끌어다 놓으면 탐색기가 처리하기 전에 이동·복사를 묻는다.</summary>
    public static bool AsksOnDropOver(string? windowClass) => StaysOpenOver(windowClass) || IsDesktop(windowClass);
}
