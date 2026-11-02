using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace GroupBy;

/// <summary>
/// 패널·메뉴·대화상자 공통 창: 작업표시줄과 같은 색의 불투명 창. 모서리는 윈도우가 둥글게 깎는다.
/// </summary>
class ThemedWindow : Window
{
    /// <summary>내용을 넣는 곳</summary>
    public readonly Border Shell;

    /// <param name="busy">메뉴·대화상자처럼, 떠 있는 동안 패널이 닫히면 안 되는 창</param>
    public ThemedWindow(bool busy = true)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Ui.Tint;
        FontFamily = Ui.Font;
        UseLayoutRounding = true;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false,
        });

        Shell = new Border();
        Content = new Border
        {
            BorderBrush = Ui.Border,
            BorderThickness = new Thickness(1),
            Child = new Border { BorderBrush = Ui.Highlight, BorderThickness = new Thickness(0, 1, 0, 0), Child = Shell },
        };

        SourceInitialized += (s, e) => Native.RoundCorners(new WindowInteropHelper(this).Handle);
        if (busy)
        {
            Ui.Busy++;
            Closed += (s, e) => Ui.Busy--;
        }
    }
}
