using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace GroupBy;

/// <summary>새 그룹 만들기 화면: 이름을 정하면 저장소 안에 같은 이름의 폴더를 만든다.</summary>
partial class GroupPanel
{
    string _newName = "새 그룹";

    void StartNewGroup()
    {
        _newName = "새 그룹";
        ShowNewGroup();
    }

    void ShowNewGroup()
    {
        ClearView(atHome: false);
        _top.Children.Add(Header("새 그룹", ShowHome, "그룹 목록"));

        var nameLabel = Ui.Label("그룹 이름", 12, Ui.SubText);
        nameLabel.Margin = new Thickness(0, 0, 0, 6);
        _root.Children.Add(nameLabel);
        var tb = Ui.Input(_newName);
        tb.Margin = new Thickness(0, 0, 0, 12);
        _root.Children.Add(tb);
        Dispatcher.BeginInvoke(new Action(() => { tb.Focus(); tb.SelectAll(); }));

        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var change = Ui.Label("변경", 12, Ui.Text);
        change.HorizontalAlignment = HorizontalAlignment.Center;
        var changeBtn = Ui.Button(change, 56, 32, 8, () =>
        {
            _newName = tb.Text;
            if (PickStorage() != null) ShowNewGroup();
        });
        DockPanel.SetDock(changeBtn, Dock.Right);
        row.Children.Add(changeBtn);
        var where = Ui.Label(Cfg.StoragePath.Length > 0 ? "저장소: " + FolderOps.Trail(Cfg.StoragePath) : "만들 때 저장소를 선택합니다.", 12, Ui.SubText);
        where.ToolTip = Cfg.StoragePath.Length > 0 ? Cfg.StoragePath : null;
        row.Children.Add(where);
        _root.Children.Add(row);

        tb.TextChanged += (s, e) => _newName = tb.Text;
        tb.KeyDown += (s, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            CreateNewGroup();
        };

        var buttons = new UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 0) };
        var cancel = Ui.Pill("취소", false, ShowHome);
        var make = Ui.Pill("만들기", true, CreateNewGroup);
        foreach (var b in new[] { cancel, make }) { b.MinWidth = 0; b.Margin = new Thickness(4, 0, 4, 0); buttons.Children.Add(b); }
        _root.Children.Add(buttons);
    }

    void CreateNewGroup()
    {
        var name = (_newName ?? "").Trim();
        if (name.Length == 0) { Dlg.Info("그룹 이름을 입력하십시오."); return; }
        if (EnsureStorage() is not { } storage) return;

        var g = new Group { Name = name, Kind = "folder", FolderPath = Storage.NewGroupPath(storage, name) };
        g.OwnedFolder = g.FolderPath;
        try { Directory.CreateDirectory(g.FolderPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dlg.Info("폴더를 만들 수 없습니다.\n" + e.Message);
            return;
        }
        Cfg.Groups.Add(g);
        App.Save();
        ShowHome();
    }
}
