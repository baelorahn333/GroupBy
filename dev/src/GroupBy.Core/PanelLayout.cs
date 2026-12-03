namespace GroupBy;

/// <summary>
/// 패널 안 크기들. 창 폭 300, 여백 15(사용자가 고른 값)에서 계산한다.
/// 그룹 상자 3개는 양쪽 끝이 제목과 나란하고 간격이 같다.
/// 항목 4열은 아이콘이 제목과 나란해 보이도록 칸을 양옆으로 조금 내민다.
/// </summary>
public record PanelLayout(double InnerWidth, double Gap, double BoxSize, double TileHeight, double MiniIcon, double ItemWidth, double ItemHeight, double ItemIcon)
{
    public const double Width = 300, Padding = 15, ItemOverhang = 8, ScreenMargin = 12;

    public static PanelLayout Default { get; } = Make();

    /// <summary>그룹 칸 cols열에 맞는 창 폭 (칸 크기는 그대로)</summary>
    public static double GroupWidth(int cols) => Padding * 2 + cols * Default.BoxSize + (cols - 1) * Default.Gap;

    /// <summary>항목 cols열에 맞는 창 폭</summary>
    public static double ItemsWidth(int cols) => Padding * 2 - ItemOverhang * 2 + cols * Default.ItemWidth;

    /// <summary>창이 화면 양옆 여백(ScreenMargin) 안에 들어가는 최대 열 수</summary>
    public static int MaxGroupColumns(double screenWidth) => Math.Max(1, (int)((screenWidth - ScreenMargin * 2 - Padding * 2 + Default.Gap) / (Default.BoxSize + Default.Gap)));
    /// <summary>창 왼쪽 위치를 화면 양옆 여백 안으로 맞춘다. 창이 화면보다 넓으면 왼쪽 여백에 붙인다.</summary>
    public static double ClampLeft(double left, double width, double areaLeft, double areaRight) =>
        Math.Clamp(left, areaLeft + ScreenMargin, Math.Max(areaLeft + ScreenMargin, areaRight - width - ScreenMargin));

    public static int MaxItemColumns(double screenWidth) => Math.Max(1, (int)((screenWidth - ScreenMargin * 2 - Padding * 2 + ItemOverhang * 2) / Default.ItemWidth));

    /// <summary>그룹 칸 안 미리보기 아이콘 크기 (2×2가 기본 크기)</summary>
    public static double PreviewIcon(GridSize g) => PreviewSpacing(g).Icon;

    /// <summary>그룹 칸 안 아이콘 크기·간격·가장자리 여백. 배열이 촘촘할수록 간격과 여백도 함께 줄어 상자를 고르게 채운다.</summary>
    public static (double Icon, double Gap, double Pad) PreviewSpacing(GridSize g)
    {
        int n = Math.Max(g.Columns, g.Rows);
        double gap = 14.0 / n, pad = 6 + 9.0 / n;
        return ((Default.BoxSize - pad * 2 - (n - 1) * gap) / n, gap, pad);
    }

    /// <summary>그룹 칸 rows행이 잘리지 않고 보이는 스크롤 영역 높이 (maxHeight를 넘으면 행 수를 줄인다)</summary>
    public static double GroupViewport(int rows, double maxHeight)
    {
        int fit = Math.Clamp((int)((maxHeight + Default.Gap) / (Default.TileHeight + Default.Gap)), 1, rows);
        return fit * Default.TileHeight + (fit - 1) * Default.Gap;
    }

    /// <summary>항목 rows행이 잘리지 않고 보이는 스크롤 영역 높이 (maxHeight를 넘으면 행 수를 줄인다)</summary>
    public static double ItemsViewport(int rows, double maxHeight) =>
        Math.Clamp((int)(maxHeight / Default.ItemHeight), 1, rows) * Default.ItemHeight;

    /// <summary>크게 보기의 칸: 이름이 세 줄까지 보이도록 넓고 높다.</summary>
    public const double ExpandedItemWidth = 128, ExpandedNameLines = 3, ExpandedTopPad = 10;
    public static double ExpandedItemHeight => ExpandedTopPad + Default.ItemIcon + 6 + 16 * ExpandedNameLines + 12;

    /// <summary>크게 보기 창이 차지할 화면 비율</summary>
    public const double ExpandedScreenShare = 0.75;

    /// <summary>크게 보기 칸 cols열에 맞는 창 폭</summary>
    public static double ExpandedWidth(int cols) => Padding * 2 - ItemOverhang * 2 + cols * ExpandedItemWidth;

    /// <summary>
    /// 크게 보기 배열: 아이콘 수와 상관없이 화면의 3/4 크기로 연다. 열 수와 보이는 행 수를 돌려준다.
    /// chromeHeight는 제목 줄·여백처럼 아이콘 밖에 쓰이는 높이다. 넘치는 행은 스크롤한다.
    /// </summary>
    public static (int Columns, int Rows) ExpandedGrid(double screenWidth, double screenHeight, double chromeHeight)
    {
        double width = Math.Min(screenWidth * ExpandedScreenShare, screenWidth - ScreenMargin * 2);
        int cols = Math.Max(1, (int)((width - Padding * 2 + ItemOverhang * 2) / ExpandedItemWidth));
        double height = Math.Min(screenHeight * ExpandedScreenShare, screenHeight - ScreenMargin * 2) - chromeHeight;
        int rows = Math.Max(1, (int)(height / ExpandedItemHeight));
        return (cols, rows);
    }

    /// <summary>끄는 아이콘을 폴더 아이콘의 가운데(폭의 가운데 절반)에 놓으면 넣기, 가장자리면 순서 바꾸기</summary>
    public static bool IsDropCenter(double x, double width) => width > 0 && x >= width / 4 && x <= width * 3 / 4;

    /// <summary>스크롤 위치를 행 단위로 맞춘다. 끝 가까이에서는 끝으로 간다 (마지막 행까지 보이게).</summary>
    public static double SnapToRow(double value, double step, double max)
    {
        if (step <= 0) return value;
        if (value >= max - step / 2) return max;
        return Math.Clamp(Math.Round(value / step) * step, 0, max);
    }

    /// <summary>끄는 동안 스크롤 영역의 위아래 가장자리에 가까우면 그쪽으로 스크롤한다 (-1 위, 1 아래, 0 멈춤).</summary>
    public static int DragScrollDirection(double y, double viewportHeight)
    {
        const double Outside = 60; // 벗어나도 인정하는 거리
        double edge = Math.Min(36, viewportHeight / 6); // 한 행만 보일 때도 가운데에서 옆으로 옮길 수 있게
        if (y >= -Outside && y < edge) return -1;
        if (y > viewportHeight - edge && y <= viewportHeight + Outside) return 1;
        return 0;
    }

    static PanelLayout Make()
    {
        const double gap = 12;
        double inner = Width - Padding * 2;
        double box = (inner - gap * 2) / 3;
        double mini = Math.Floor(box * 0.84 / 2 * 0.8);
        double itemW = (inner + ItemOverhang * 2) / 4;
        double icon = Math.Min(52, Math.Floor(itemW - 26));
        return new PanelLayout(inner, gap, box, box + 26, mini, itemW, icon + 36, icon);
    }
}
