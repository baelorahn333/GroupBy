using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace GroupBy;

/// <summary>외장 저장소: 연결되면 USB 단추가 나타나고, "항상 그룹에 추가"를 켠 저장소는 칸으로도 보인다.</summary>
partial class GroupPanel
{
    FrameworkElement DriveButton()
    {
        var button = Ui.Button(Ui.Glyph(Ui.GlyphUsb, 18, 1.4), 36, 36, 10, OpenDriveFromButton, "외장 저장소");
        button.Margin = new Thickness(0, -6, 0, -6);
        button.MouseRightButtonUp += (s, e) =>
        {
            e.Handled = true;
            var drives = App.Drives;
            if (drives.Count == 1) PopupMenu.ShowAt(MouseDip(), DriveMenu(drives[0]));
            else if (drives.Count > 1) PopupMenu.ShowAt(MouseDip(), drives.Select(d => Mi.Group(ExternalDrives.Title(d), DriveMenu(d))).ToList());
        };
        return button;
    }

    void OpenDriveFromButton()
    {
        var drives = App.Drives;
        if (drives.Count == 1) ShowGroup(ExternalDrives.GroupFor(drives[0]));
        else if (drives.Count > 1) PopupMenu.ShowAt(MouseDip(), drives.Select(d => Mi.Of(ExternalDrives.Title(d), () => ShowGroup(ExternalDrives.GroupFor(d)))).ToList());
    }

    List<Mi> DriveMenu(ExternalDrive d) => new()
    {
        Mi.Of("열기", () => ShowGroup(ExternalDrives.GroupFor(d))),
        Mi.Of("탐색기에서 열기", () => OpenDriveInExplorer(d.Root)),
        Mi.Line(),
        Mi.Of("항상 그룹에 추가", () => SetDrivePinned(d, !ExternalDrives.IsPinned(Cfg, d)), check: ExternalDrives.IsPinned(Cfg, d), note: "연결되면 그룹 목록에 표시합니다."),
    };

    void SetDrivePinned(ExternalDrive d, bool pinned)
    {
        ExternalDrives.SetPinned(Cfg, d, pinned);
        App.Save();
        if (_atHome) ShowHome();
    }

    static void OpenDriveInExplorer(string root)
    {
        if (!Directory.Exists(root)) { Dlg.Info("저장소를 찾을 수 없습니다. 연결이 해제되었습니다."); return; }
        try { Process.Start(new ProcessStartInfo(root) { UseShellExecute = true }); }
        catch (Win32Exception e) { Dlg.Info("저장소를 열 수 없습니다.\n" + e.Message); }
    }

    /// <summary>저장소가 연결되거나 해제되었을 때. 파일 작업 중이거나 끄는 중이면 다음에 화면을 그릴 때 반영된다.</summary>
    void OnDrivesChanged()
    {
        if (_closed || Ui.Busy != 0 || _dragGroup != null) return;
        if (_open is { IsDrive: true } g)
        {
            if (App.Drives.Any(d => d.Id == g.DriveId)) return;
            ShowHome();
            ShowToast("외장 저장소의 연결이 해제되었습니다.", null, null);
            return;
        }
        if (_atHome && _toast == null) ShowHome(); // 알림의 실행 취소를 지우지 않는다
    }
}
