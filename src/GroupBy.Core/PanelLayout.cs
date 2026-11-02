namespace GroupBy;

/// <summary>창 크기와 여백에서 계산한 패널 안 크기들 (그룹 3열, 항목 4열).</summary>
public record PanelLayout(double InnerWidth, double BoxSize, double TileHeight, double MiniIcon, double ItemWidth, double ItemHeight, double ItemIcon)
{
    public const double MinWidth = 280, MaxWidth = 560, MinPadding = 6, MaxPadding = 32;

    public static PanelLayout For(double width, double padding)
    {
        double inner = width - padding * 2;
        double box = Math.Floor(inner / 3 - 12);
        double mini = Math.Floor(box * 0.38 - 4);
        double itemW = inner / 4;
        double icon = Math.Min(52, Math.Floor(itemW - 26));
        return new PanelLayout(inner, box, box + 34, mini, itemW, icon + 40, icon);
    }
}
