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

    /// <summary>뒤를 흐리게 할지</summary>
    public static bool Blur { get; private set; }

    static Ui() => Apply(Skins.Default, Skins.Default.Alpha, Skins.Default.Blur);

    public static void Apply(Skin s, double alpha, bool blur)
    {
        S = s;
        Blur = blur;
        var tint = C(s.Tint);
        tint.A = (byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255);
        Tint = Frozen(new SolidColorBrush(tint));
        Border = Frozen(new SolidColorBrush(C(s.Border)));
        Highlight = Frozen(new SolidColorBrush(C(s.Highlight)));
        Text = Frozen(new SolidColorBrush(C(s.Text)));
        SubText = Frozen(new SolidColorBrush(C(s.SubText)));
        Faint = Frozen(new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)));
        Hover = Frozen(new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)));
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

    public const string GlyphBack = "M15 18 L9 12 L15 6";
    public const string GlyphPlus = "M12 5 V19 M5 12 H19";
    public const string GlyphFolder = "M3 6 A2 2 0 0 1 5 4 H9 L11 6 H19 A2 2 0 0 1 21 8 V18 A2 2 0 0 1 19 20 H5 A2 2 0 0 1 3 18 Z";
    public const string GlyphGear = "M12 9 A3 3 0 1 0 12.01 9 Z M12 2 V5 M12 19 V22 M2 12 H5 M19 12 H22 M4.9 4.9 L7 7 M17 17 L19.1 19.1 M4.9 19.1 L7 17 M17 7 L19.1 4.9";

    /// <summary>유리 상자: 옅은 흰 채움 + 1px 테두리 + 위쪽 빛 반사</summary>
    public static Border GlassBox(double w, double h, double radius, UIElement child = null)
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

    /// <summary>둥근 글자 버튼. primary면 흰 바탕에 검은 글자.</summary>
    public static Border Pill(string text, bool primary, Action click)
    {
        var b = new Border
        {
            MinWidth = 88, Height = 44, Padding = new Thickness(18, 0, 18, 0), CornerRadius = new CornerRadius(10),
            Background = primary ? Text : Faint, Cursor = Cursors.Hand,
            Child = Label(text, 14, primary ? new SolidColorBrush(Color.FromRgb(8, 8, 8)) : Text, primary ? FontWeights.SemiBold : FontWeights.Normal),
        };
        ((TextBlock)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
        b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click?.Invoke(); };
        return b;
    }

    /// <summary>끌어서 0~1 값을 고르는 얇은 막대. changed는 움직이는 동안, released는 놓을 때 불린다.</summary>
    public static FrameworkElement Slider(double value, Action<double> changed, Action released)
    {
        const double thumb = 18;
        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Border, VerticalAlignment = VerticalAlignment.Center };
        var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Text, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var knob = new Border { Width = thumb, Height = thumb, CornerRadius = new CornerRadius(thumb / 2), Background = Text, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var host = new Grid { Height = 44, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        host.Children.Add(track);
        host.Children.Add(fill);
        host.Children.Add(knob);

        void Draw()
        {
            double x = value * Math.Max(0, host.ActualWidth - thumb);
            knob.Margin = new Thickness(x, 0, 0, 0);
            fill.Width = x + thumb / 2;
        }
        void Pick(MouseEventArgs e)
        {
            double w = Math.Max(1, host.ActualWidth - thumb);
            value = Math.Clamp((e.GetPosition(host).X - thumb / 2) / w, 0, 1);
            Draw();
            changed(value);
        }
        host.SizeChanged += (s, e) => Draw();
        host.MouseLeftButtonDown += (s, e) => { host.CaptureMouse(); Pick(e); e.Handled = true; };
        host.MouseMove += (s, e) => { if (host.IsMouseCaptured) Pick(e); };
        host.MouseLeftButtonUp += (s, e) => { if (host.IsMouseCaptured) { host.ReleaseMouseCapture(); released(); } e.Handled = true; };
        return host;
    }

    public static TextBox Input(string text) => new()
    {
        Text = text, FontSize = 15, FontFamily = Font, Foreground = Text, CaretBrush = Text,
        Background = Faint, BorderBrush = Border, BorderThickness = new Thickness(1),
        Padding = new Thickness(10, 10, 10, 10), VerticalContentAlignment = VerticalAlignment.Center,
    };
}
