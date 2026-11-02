namespace GroupBy;

/// <summary>
/// 패널 안 크기들. 창 폭 300, 여백 15(사용자가 고른 값)에서 계산한다.
/// 그룹 상자 3개는 양쪽 끝이 제목과 나란하고 간격이 같다.
/// 항목 4열은 아이콘이 제목과 나란해 보이도록 칸을 양옆으로 조금 내민다.
/// </summary>
public record PanelLayout(double InnerWidth, double Gap, double BoxSize, double TileHeight, double MiniIcon, double ItemWidth, double ItemHeight, double ItemIcon)
{
    public const double Width = 300, Padding = 15, ItemOverhang = 8;

    public static PanelLayout Default { get; } = Make();

    static PanelLayout Make()
    {
        const double gap = 12;
        double inner = Width - Padding * 2;
        double box = (inner - gap * 2) / 3;
        double mini = Math.Floor(box * 0.38 - 4);
        double itemW = (inner + ItemOverhang * 2) / 4;
        double icon = Math.Min(52, Math.Floor(itemW - 26));
        return new PanelLayout(inner, gap, box, box + 26, mini, itemW, icon + 36, icon);
    }
}
