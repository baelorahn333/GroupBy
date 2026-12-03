namespace GroupBy;

/// <summary>칸 배열: 열×행. 행을 넘는 항목은 스크롤한다. Columns가 0이면 가로 한 줄(항목 수만큼 열).</summary>
public record GridSize(int Columns, int Rows)
{
    public const int MaxColumns = 12, MaxRows = 30, MaxPreview = 6;

    public static GridSize SingleRow { get; } = new(0, 1);

    public bool IsSingleRow => Columns == 0 && Rows == 1;
    public bool IsValid => IsSingleRow || (Columns is >= 1 and <= MaxColumns && Rows is >= 1 and <= MaxRows);

    public const int MinSingleRowMax = 2;

    /// <summary>직접 입력한 배열을 읽는다. 행,열 한 가지만 받는다("3,4"는 3행 4열). "4x3" 같은 다른 형식은 받지 않는다.</summary>
    public static bool TryParse(string text, out GridSize grid)
    {
        grid = SingleRow;
        var p = (text ?? "").Split(',', '，');
        if (p.Length != 2 || !int.TryParse(p[0].Trim(), out var r) || !int.TryParse(p[1].Trim(), out var c)) return false;
        var g = new GridSize(c, r);
        if (c < 1 || !g.IsValid) return false;
        grid = g;
        return true;
    }

    /// <summary>가로 한 줄의 최대 그룹 수를 읽는다.</summary>
    public static bool TryParseSingleRowMax(string text, out int max) =>
        int.TryParse((text ?? "").Trim(), out max) && IsSingleRowMax(max);

    public static bool IsSingleRowMax(int max) => max is >= MinSingleRowMax and <= MaxColumns;

    /// <summary>항목 수와 화면 폭(maxColumns)에 맞춘 실제 열 수.</summary>
    public int ColumnsFor(int itemCount, int maxColumns) =>
        IsSingleRow ? Math.Clamp(itemCount, 2, Math.Max(2, maxColumns)) : Math.Min(Columns, maxColumns);

    public override string ToString() => IsSingleRow ? "가로 한 줄" : $"{Columns}×{Rows}";
}
