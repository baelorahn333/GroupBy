namespace GroupBy;

/// <summary>고정 아이콘을 눌러 켜진 두 번째 실행이, 이미 켜진 Group by에게 보내는 한 줄 신호.</summary>
public static class Ipc
{
    public const string PipeName = "GroupBy.Panel.v1";

    public static string FormatToggle(int x, int y) => $"toggle {x} {y}";

    public static bool TryParse(string? line, out int x, out int y)
    {
        x = y = 0;
        var p = (line ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return p.Length == 3 && p[0] == "toggle" && int.TryParse(p[1], out x) && int.TryParse(p[2], out y);
    }
}
