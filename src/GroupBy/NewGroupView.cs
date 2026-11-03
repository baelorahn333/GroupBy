using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

namespace GroupBy;

/// <summary>새 그룹 만들기 화면: 이름, 종류(목록/폴더), 연결할 폴더 (시안 NewGroup).</summary>
partial class GroupPanel
{
    string _newName = "새 그룹";
    bool _newIsFolder;
    bool _newExisting;       // 기존 폴더 연결
    string _newPickedParent; // 새 폴더를 만들 곳 (null이면 문서)
    string _newPickedFolder; // 연결할 폴더

    static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    void StartNewGroup()
    {
        _newName = "새 그룹";
        _newIsFolder = false;
        _newExisting = false;
        _newPickedParent = null;
        _newPickedFolder = null;
        ShowNewGroup(focusName: true);
    }

    string NewFolderPath() => _newPickedParent == null
        ? FolderOps.NewGroupFolder(Documents, _newName)
        : Path.Combine(_newPickedParent, FolderOps.UniqueName(_newPickedParent, Exporter.SafeName(_newName)));

    void ShowNewGroup(bool focusName = false)
    {
        ClearView(atHome: false);
        _top.Children.Add(Header("새 그룹", ShowHome, "그룹 목록"));

        var nameLabel = Ui.Label("그룹 이름", 12, Ui.SubText);
        nameLabel.Margin = new Thickness(0, 0, 0, 6);
        _root.Children.Add(nameLabel);
        var tb = Ui.Input(_newName);
        tb.Margin = new Thickness(0, 0, 0, 12);
        _root.Children.Add(tb);
        if (focusName) Dispatcher.BeginInvoke(new Action(() => { tb.Focus(); tb.SelectAll(); }));

        var kinds = new UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 12) };
        kinds.Children.Add(KindCard("목록 그룹", "파일을 이동하지 않고 바로 가기만 모읍니다. 프로그램과 사이트도 등록할 수 있습니다.", Ui.GlyphGrid, !_newIsFolder, () => { _newIsFolder = false; ShowNewGroup(); }));
        kinds.Children.Add(KindCard("폴더 그룹", "실제 폴더와 연결됩니다. 파일을 그 폴더로 이동하거나 복사하여 보관합니다.", Ui.GlyphFolder, _newIsFolder, () => { _newIsFolder = true; ShowNewGroup(); }));
        _root.Children.Add(kinds);

        TextBlock pathLabel = null;
        if (_newIsFolder)
        {
            var seg = new UniformGrid { Columns = 2, Margin = new Thickness(-2, 0, -2, 8) };
            seg.Children.Add(Segment("새 폴더 만들기", !_newExisting, () => { _newExisting = false; ShowNewGroup(); }));
            seg.Children.Add(Segment("기존 폴더 연결", _newExisting, () =>
            {
                _newExisting = true;
                if (_newPickedFolder == null) PickExisting();
                ShowNewGroup();
            }));
            _root.Children.Add(seg);

            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var change = Ui.Label("위치 변경", 12, Ui.Text);
            change.HorizontalAlignment = HorizontalAlignment.Center;
            var changeBtn = Ui.Button(change, 76, 32, 8, () =>
            {
                if (_newExisting) PickExisting();
                else if (PickFolder("새 폴더 위치 선택") is { } p) _newPickedParent = p;
                ShowNewGroup();
            });
            DockPanel.SetDock(changeBtn, Dock.Right);
            row.Children.Add(changeBtn);
            pathLabel = Ui.Label("", 12, Ui.SubText);
            row.Children.Add(pathLabel);
            _root.Children.Add(row);
        }

        void ShowPath()
        {
            if (pathLabel == null) return;
            var p = _newExisting ? _newPickedFolder : NewFolderPath();
            pathLabel.Text = p == null ? "폴더를 선택하십시오." : FolderOps.Trail(p);
            pathLabel.ToolTip = p;
        }
        ShowPath();
        tb.TextChanged += (s, e) => { _newName = tb.Text; ShowPath(); };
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

    void PickExisting()
    {
        if (PickFolder("연결할 폴더 선택") is { } p) _newPickedFolder = p;
    }

    void CreateNewGroup()
    {
        var name = (_newName ?? "").Trim();
        if (name.Length == 0) { Dlg.Info("그룹 이름을 입력하십시오."); return; }

        var g = new Group { Name = name };
        if (_newIsFolder)
        {
            g.Kind = "folder";
            if (_newExisting)
            {
                if (_newPickedFolder == null) { Dlg.Info("연결할 폴더를 선택하십시오."); return; }
                g.FolderPath = _newPickedFolder;
            }
            else
            {
                g.FolderPath = NewFolderPath();
                try { Directory.CreateDirectory(g.FolderPath); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Dlg.Info("폴더를 만들 수 없습니다.\n" + e.Message);
                    return;
                }
            }
        }
        Cfg.Groups.Add(g);
        App.Save();
        ShowHome();
    }

    static FrameworkElement KindCard(string title, string note, string glyph, bool selected, Action pick)
    {
        var sp = new StackPanel { Margin = new Thickness(12) };
        var icon = Ui.Glyph(glyph, 22, 1.6);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.Margin = new Thickness(0, 0, 0, 8);
        sp.Children.Add(icon);
        var t = Ui.Label(title, 13, Ui.Text, FontWeights.Medium);
        t.Margin = new Thickness(0, 0, 0, 4);
        sp.Children.Add(t);
        var n = Ui.Label(note, 11, Ui.SubText);
        n.TextWrapping = TextWrapping.Wrap;
        n.TextTrimming = TextTrimming.None;
        sp.Children.Add(n);

        var card = Ui.Button(sp, double.NaN, double.NaN, 12, pick);
        card.Margin = new Thickness(4, 0, 4, 0);
        card.BorderThickness = new Thickness(1);
        card.BorderBrush = selected ? Ui.Text : Ui.Border;
        if (selected) { card.Background = Ui.Faint; card.MouseLeave += (s, e) => card.Background = Ui.Faint; }
        return card;
    }

    static FrameworkElement Segment(string text, bool selected, Action pick)
    {
        var l = Ui.Label(text, 12, selected ? Ui.Text : Ui.SubText);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        var b = Ui.Button(l, double.NaN, 36, 8, pick);
        b.Margin = new Thickness(2, 0, 2, 0);
        if (selected) { b.Background = Ui.Faint; b.MouseLeave += (s, e) => b.Background = Ui.Faint; }
        return b;
    }
}
