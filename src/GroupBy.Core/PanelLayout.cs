namespace GroupBy;

/// <summary>
/// 창 크기와 여백에서 계산한 패널 안 크기들. 그룹 상자 3개는 양쪽 끝이 제목과 나란하고 간격이 같다.
/// 항목 4열은 아이콘이 제목과 나란해 보이도록 칸을 양옆으로 조금 내민다.
/// </summary>
public record PanelLayout(double InnerWidth, double Gap, double BoxSize, double TileHeight, double MiniIcon, double ItemWidth, double ItemHeight, double ItemIcon)
{
    public const double MinWidth = 280, MaxWidth = 560, MinPadding = 6, MaxPadding = 32;
    public const double ItemOverhang = 8;

    public static PanelLayout For(double width, double padding)
    {
        const double gap = 12;
        double inner = width - padding * 2;
        double box = (inner - gap * 2) / 3;
        double mini = Math.Floor(box * 0.38 - 4);
        double itemW = (inner + ItemOverhang * 2) / 4;
        double icon = Math.Min(52, Math.Floor(itemW - 26));
        return new PanelLayout(inner, gap, box, box + 26, mini, itemW, icon + 36, icon);
    }
}
