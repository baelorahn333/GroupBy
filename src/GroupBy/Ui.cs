using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GroupBy;

/// <summary>스킨에서 만든 브러시와 공통 화면 조각. 화면 코드는 색을 직접 쓰지 않는다.</summary>
static class Ui
{
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI, Malgun Gothic");

    public static Skin S { get; private set; } = Skins.Default;
    public static Brush Tint { get; private set; }
    public static Brush Border { get; private set; }
    public static Brush Highlight { get; private set; }
    public static Brush Text { get; private set; }
    public static Brush SubText { get; private set; }
    /// <summary>유리 상자·눌림 표시용 옅은 흰색</summary>
    public static Brush Faint { get; private set; }
    public static Brush Hover { get; private set; }

    /// <summary>열려 있는 창 수 (메뉴·대화상자). 0이 아니면 패널이 닫히지 않는다.</summary>
    public static int Busy;

    static Ui() => Apply(Skins.ForTaskbar(false, null));

    public static void Apply(Skin s)
    {
        S = s;
        Tint = Frozen(new SolidColorBrush(C(s.Tint)));
        Border = Frozen(new SolidColorBrush(C(s.Border)));
        Highlight = Frozen(new SolidColorBrush(C(s.Highlight)));
        Text = Frozen(new SolidColorBrush(C(s.Text)));
        SubText = Frozen(new SolidColorBrush(C(s.SubText)));
        byte shade = Skins.IsDark(s.Tint) ? (byte)0xFF : (byte)0x00;
        Faint = Frozen(new SolidColorBrush(Color.FromArgb(0x1A, shade, shade, shade)));
        Hover = Frozen(new SolidColorBrush(Color.FromArgb(0x1F, shade, shade, shade)));
    }

    public static Color C(string hex)
    {
        Skins.TryParseColor(hex, out var v);
        return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    static Brush Frozen(Brush b) { b.Freeze(); return b; }

    public static TextBlock Label(string text, double size, Brush color, FontWeight? weight = null) => new()
    {
        Text = text, FontSize = size, Foreground = color, FontFamily = Font,
        FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>얇은 선 아이콘 (24×24 기준 경로)</summary>
    public static Path Glyph(string data, double size, double stroke = 1.8) => new()
    {
        Data = Geometry.Parse(data), Width = size, Height = size, Stretch = Stretch.Uniform,
        Stroke = Text, StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false,
    };

    public const string GlyphGrid = "M3 3 H10 V10 H3 Z M14 3 H21 V10 H14 Z M3 14 H10 V21 H3 Z M14 14 H21 V21 H14 Z";
    public const string GlyphBack = "M15 18 L9 12 L15 6";
    public const string GlyphPlus = "M12 5 V19 M5 12 H19";
    public const string GlyphFolder = "M3 6 A2 2 0 0 1 5 4 H9 L11 6 H19 A2 2 0 0 1 21 8 V18 A2 2 0 0 1 19 20 H5 A2 2 0 0 1 3 18 Z";
    // 사용자가 고른 설정 아이콘 (512 기준으로 그림)
    public const string GlyphGear = "M212.0,78.0 L222.0,22.0 Q225.0,10.0 237.0,10.0 L275.0,10.0 Q287.0,10.0 290.0,22.0 L300.0,78.0 Q326.8,85.1 350.8,99.0 L397.4,66.5 Q408.0,60.1 416.5,68.6 L443.4,95.5 Q451.9,104.0 445.5,114.6 L413.0,161.2 Q426.9,185.2 434.0,212.0 L490.0,222.0 Q502.0,225.0 502.0,237.0 L502.0,275.0 Q502.0,287.0 490.0,290.0 L434.0,300.0 Q426.9,326.8 413.0,350.8 L445.5,397.4 Q451.9,408.0 443.4,416.5 L416.5,443.4 Q408.0,451.9 397.4,445.5 L350.8,413.0 Q326.8,426.9 300.0,434.0 L290.0,490.0 Q287.0,502.0 275.0,502.0 L237.0,502.0 Q225.0,502.0 222.0,490.0 L212.0,434.0 Q185.2,426.9 161.2,413.0 L114.6,445.5 Q104.0,451.9 95.5,443.4 L68.6,416.5 Q60.1,408.0 66.5,397.4 L99.0,350.8 Q85.1,326.8 78.0,300.0 L22.0,290.0 Q10.0,287.0 10.0,275.0 L10.0,237.0 Q10.0,225.0 22.0,222.0 L78.0,212.0 Q85.1,185.2 99.0,161.2 L66.5,114.6 Q60.1,104.0 68.6,95.5 L95.5,68.6 Q104.0,60.1 114.6,66.5 L161.2,99.0 Q185.2,85.1 212.0,78.0 Z M256,160 A96,96 0 1 0 256.01,160 Z";

    /// <summary>아이콘 상자: 옅은 채움 + 1px 테두리</summary>
    public static Border TileBox(double w, double h, double radius, UIElement child = null)
    {
        var inner = new Border
        {
            CornerRadius = new CornerRadius(radius),
            BorderBrush = Highlight,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = child,
        };
        return new Border
        {
            Width = w, Height = h, CornerRadius = new CornerRadius(radius),
            Background = Faint, BorderBrush = Border, BorderThickness = new Thickness(1),
            Child = inner, SnapsToDevicePixels = true,
        };
    }

    /// <summary>눌러서 동작하는 투명 버튼 (마우스를 올리면 살짝 밝아짐).</summary>
    public static Border Button(UIElement content, double w, double h, double radius, Action click, string tip = null)
    {
        var b = new Border
        {
            Width = w, Height = h, CornerRadius = new CornerRadius(radius), Background = Brushes.Transparent,
            Child = content, Cursor = Cursors.Hand, ToolTip = tip, Focusable = false,
        };
        b.MouseEnter += (s, e) => b.Background = Hover;
        b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click?.Invoke(); };
        return b;
    }

    /// <summary>두 번 눌러야 동작하게 한다. 화면이 바뀌어도 뒤따르는 버튼 놓기가 새 화면을 누르지 않도록 놓을 때 실행한다.</summary>
    public static void OnDoubleClick(FrameworkElement element, Action action)
    {
        bool armed = false;
        element.MouseLeftButtonDown += (s, e) => armed = e.ClickCount == 2;
        // 일반 버튼 처리가 먼저 Handled로 표시하므로, 표시된 이벤트도 받는다
        element.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) =>
        {
            if (!armed) return;
            armed = false;
            action();
        }), handledEventsToo: true);
    }

    /// <summary>둥근 글자 버튼. primary면 글자색 바탕.</summary>
    public static Border Pill(string text, bool primary, Action click)
    {
        var b = new Border
        {
            MinWidth = 88, Height = 44, Padding = new Thickness(18, 0, 18, 0), CornerRadius = new CornerRadius(10),
            Background = primary ? Text : Faint, Cursor = Cursors.Hand,
            Child = Label(text, 14, primary ? Tint : Text, primary ? FontWeights.SemiBold : FontWeights.Normal),
        };
        b.MouseLeftButtonDown += (s, e) => e.Handled = true; // 창 끌기가 버튼 클릭을 가로채지 않게
        ((TextBlock)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
        b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click?.Invoke(); };
        return b;
    }

    /// <summary>파일·폴더 고르는 창. 떠 있는 동안 패널이 닫히지 않게 한다.</summary>
    /// <summary>표준 스크롤 막대 모양: 위아래로 움직이는 막대 하나. 색은 스킨에서 가져온다.</summary>
    public static ControlTemplate ScrollBarTemplate()
    {
        var color = ((SolidColorBrush)SubText).Color;
        const string ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        const string page = "<ControlTemplate TargetType=\"RepeatButton\"><Border Background=\"Transparent\"/></ControlTemplate>";
        return (ControlTemplate)System.Windows.Markup.XamlReader.Parse($"""
            <ControlTemplate {ns} TargetType="ScrollBar">
              <Grid Background="Transparent">
                <Track x:Name="PART_Track" IsDirectionReversed="True">
                  <Track.DecreaseRepeatButton><RepeatButton Command="ScrollBar.PageUpCommand" Focusable="False" Template="{"{"}DynamicResource p{"}"}"/></Track.DecreaseRepeatButton>
                  <Track.IncreaseRepeatButton><RepeatButton Command="ScrollBar.PageDownCommand" Focusable="False" Template="{"{"}DynamicResource p{"}"}"/></Track.IncreaseRepeatButton>
                  <Track.Thumb>
                    <Thumb MinHeight="24" Focusable="False">
                      <Thumb.Template>
                        <ControlTemplate TargetType="Thumb">
                          <Border x:Name="b" Width="6" CornerRadius="3" HorizontalAlignment="Center" Background="{color}" Opacity="0.55"/>
                          <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Opacity" Value="0.85"/></Trigger>
                            <Trigger Property="IsDragging" Value="True"><Setter TargetName="b" Property="Opacity" Value="1"/></Trigger>
                          </ControlTemplate.Triggers>
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                </Track>
                <Grid.Resources>{page.Replace("<ControlTemplate ", "<ControlTemplate x:Key=\"p\" ")}</Grid.Resources>
              </Grid>
            </ControlTemplate>
            """);
    }

    /// <summary>가로 스크롤 막대 모양: 좌우로 움직이는 막대 하나.</summary>
    public static ControlTemplate RowScrollBarTemplate()
    {
        var color = ((SolidColorBrush)SubText).Color;
        const string ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        return (ControlTemplate)System.Windows.Markup.XamlReader.Parse($"""
            <ControlTemplate {ns} TargetType="ScrollBar">
              <Grid Background="Transparent">
                <Grid.Resources><ControlTemplate x:Key="p" TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></Grid.Resources>
                <Track x:Name="PART_Track">
                  <Track.DecreaseRepeatButton><RepeatButton Command="ScrollBar.PageLeftCommand" Focusable="False" Template="{"{"}DynamicResource p{"}"}"/></Track.DecreaseRepeatButton>
                  <Track.IncreaseRepeatButton><RepeatButton Command="ScrollBar.PageRightCommand" Focusable="False" Template="{"{"}DynamicResource p{"}"}"/></Track.IncreaseRepeatButton>
                  <Track.Thumb>
                    <Thumb MinWidth="24" Focusable="False">
                      <Thumb.Template>
                        <ControlTemplate TargetType="Thumb">
                          <Border x:Name="b" Height="6" CornerRadius="3" VerticalAlignment="Center" Background="{color}" Opacity="0.55"/>
                          <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Opacity" Value="0.85"/></Trigger>
                            <Trigger Property="IsDragging" Value="True"><Setter TargetName="b" Property="Opacity" Value="1"/></Trigger>
                          </ControlTemplate.Triggers>
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                </Track>
              </Grid>
            </ControlTemplate>
            """);
    }

    public static bool? Modal(Microsoft.Win32.CommonDialog d)
    {
        Busy++;
        try { return d.ShowDialog(); }
        finally { Busy--; }
    }

    public static TextBox Input(string text) => new()
    {
        Text = text, FontSize = 15, FontFamily = Font, Foreground = Text, CaretBrush = Text,
        Background = Faint, BorderBrush = Border, BorderThickness = new Thickness(1),
        Padding = new Thickness(10, 10, 10, 10), VerticalContentAlignment = VerticalAlignment.Center,
    };
}
