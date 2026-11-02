namespace GroupBy;

/// <summary>패널 밖을 눌러도 패널을 닫지 않는 경우.</summary>
public static class FocusRule
{
    /// <summary>파일 탐색기와 바탕화면: 파일을 끌어오는 곳이라 패널이 떠 있어야 한다.</summary>
    public static bool StaysOpenOver(string? windowClass) =>
        windowClass is "CabinetWClass" or "Progman" or "WorkerW";
}
