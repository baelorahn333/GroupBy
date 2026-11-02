using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace GroupBy;

/// <summary>
/// 유리 창 공통: 윈도우 11 아크릴(진짜 흐림) 위에 스킨 색을 옅게 깔고, 1px 테두리와 위쪽 빛 반사를 그린다.
/// 모서리는 윈도우가 둥글게 깎는다. 패널·메뉴·대화상자가 모두 이 창을 쓴다.
/// </summary>
class GlassWindow : Window
{
    /// <summary>내용을 넣는 곳</summary>
    public readonly Border Shell;

    /// <param name="busy">메뉴·대화상자처럼, 떠 있는 동안 패널이 닫히면 안 되는 창</param>
    public GlassWindow(bool busy = true)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Transparent;
        FontFamily = Ui.Font;
        UseLayoutRounding = true;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false,
        });

        Shell = new Border();
        Content = new Border
        {
            Background = Brushes.Transparent,
            BorderBrush = Ui.Border,
            BorderThickness = new Thickness(1),
            Child = new Border { BorderBrush = Ui.Highlight, BorderThickness = new Thickness(0, 1, 0, 0), Child = Shell },
        };

        // 흐림이 없으면 뒤가 그대로 비치므로, 어떤 배경에서도 글자가 보이게 옅은 그림자를 준다
        if (!Ui.S.Blur)
            Shell.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 6, ShadowDepth = 0, Opacity = 0.9 };

        SourceInitialized += (s, e) =>
        {
            var src = (HwndSource)PresentationSource.FromVisual(this);
            src.CompositionTarget.BackgroundColor = Colors.Transparent;
            var tint = ((SolidColorBrush)Ui.Tint).Color;
            uint argb = (uint)tint.A << 24 | (uint)tint.R << 16 | (uint)tint.G << 8 | tint.B;
            if (!Native.ApplyGlass(src.Handle, argb, Ui.S.Blur))
                ((Border)Content).Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1E, 0x29, 0x3B)); // 아크릴이 없는 윈도우: 어두운 반투명
        };
        if (busy)
        {
            Ui.Busy++;
            Closed += (s, e) => Ui.Busy--;
        }
    }
}
