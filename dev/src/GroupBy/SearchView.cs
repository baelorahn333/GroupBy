using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GroupBy;

/// <summary>파일 검색 화면: 모든 그룹 안에서 이름으로 찾는다. 파일은 읽기만 한다.</summary>
partial class GroupPanel
{
    const double SearchRowHeight = 44;
    const int SearchVisibleRows = 8;

    CancellationTokenSource _searchCts;
    DispatcherTimer _searchTimer;
    StackPanel _searchRows;
    TextBlock _searchStatus;

    void ShowSearch()
    {
        ClearView(atHome: false);
        _top.Children.Add(Header("파일 검색", ShowHome, "그룹 목록"));

        var box = Ui.Input("");
        box.Margin = new Thickness(0, 0, 0, PanelLayout.Padding);
        _top.Children.Add(box);
        Dispatcher.BeginInvoke(new Action(() => box.Focus()));

        _rowStep = SearchRowHeight;
        _scroll.MaxHeight = SearchRowHeight * SearchVisibleRows;
        _searchRows = new StackPanel();
        _root.Children.Add(_searchRows);
        // 안내 문구는 스크롤 밖에 둔다 (끝까지 내려도 행이 잘려 보이지 않게)
        _searchStatus = Ui.Label("파일 이름을 입력하십시오.", 12, Ui.SubText);
        _searchStatus.Margin = new Thickness(0, -6, 0, PanelLayout.Padding);
        _top.Children.Add(_searchStatus);

        // 글자를 칠 때마다 찾지 않고, 입력이 잠깐 멈추면 찾는다
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (s, e) =>
        {
            ((DispatcherTimer)s).Stop();
            StartSearch(box.Text);
        }, Dispatcher);
        timer.Stop();
        _searchTimer = timer;
        box.TextChanged += (s, e) =>
        {
            timer.Stop();
            if (_searchTimer == timer) timer.Start(); // 화면을 떠난 뒤 한글 입력이 끝나도 다시 찾지 않는다
        };
    }

    void StopSearch()
    {
        _searchTimer?.Stop();
        _searchTimer = null;
        _searchCts?.Cancel();
        _searchCts = null;
        _searchRows = null;
        _searchStatus = null;
    }

    void StartSearch(string query)
    {
        _searchCts?.Cancel();
        _searchRows.Children.Clear();
        _scroll.ScrollToTop();
        if (string.IsNullOrWhiteSpace(query))
        {
            _searchCts = null;
            SetSearchStatus("파일 이름을 입력하십시오.");
            return;
        }
        SetSearchStatus("찾는 중입니다.");

        var cts = new CancellationTokenSource();
        _searchCts = cts;
        var ct = cts.Token;
        var groups = Cfg.Groups.ToList(); // 찾는 동안 그룹 목록이 바뀌어도 괜찮게
        _ = Task.Run(() =>
        {
            int found = 0;
            var batch = new List<SearchHit>();
            var sent = System.Diagnostics.Stopwatch.StartNew();
            void Send()
            {
                var hits = batch;
                batch = new List<SearchHit>();
                sent.Restart();
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => AddSearchRows(hits, ct)));
            }
            try
            {
                foreach (var hit in FileSearch.Find(groups, query, ct))
                {
                    found++;
                    batch.Add(hit);
                    if (batch.Count >= 20 || sent.ElapsedMilliseconds > 100) Send(); // 오래 걸려도 찾은 것부터 보이게
                }
                if (batch.Count > 0) Send();
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    SetSearchStatus(found == 0 ? "일치하는 항목이 없습니다."
                        : found >= FileSearch.MaxHits ? $"일치하는 항목이 많아 {FileSearch.MaxHits}개까지 표시합니다."
                        : null);
                }));
            }
            catch (Exception e) // 뒤에서 실행되므로 놓치면 "찾는 중입니다."에서 멈춘다
            {
                App.Log("검색 실패: " + e.Message);
                if (batch.Count > 0) Send(); // 찾아 둔 결과는 보여 준다
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!ct.IsCancellationRequested) SetSearchStatus("검색 중 오류가 발생했습니다.");
                }));
            }
        });
    }

    void SetSearchStatus(string text)
    {
        if (_searchStatus == null) return;
        _searchStatus.Text = text ?? "";
        _searchStatus.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
    }

    void AddSearchRows(List<SearchHit> hits, CancellationToken ct)
    {
        if (ct.IsCancellationRequested || _searchRows == null) return;
        foreach (var hit in hits) _searchRows.Children.Add(SearchRow(hit));
    }

    FrameworkElement SearchRow(SearchHit hit)
    {
        var it = hit.Item ?? Launcher.FromPath(hit.Path);
        var g = hit.Group;

        var row = new DockPanel { Margin = new Thickness(6, 0, 6, 0) };
        var icon = Icons.Element(it, 26);
        icon.Margin = new Thickness(0, 0, 10, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(icon);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Label(it.Name, 13, Ui.Text));
        text.Children.Add(Ui.Label(FileSearch.Where(hit), 11, Ui.SubText));
        row.Children.Add(text);

        var tile = Ui.Button(row, double.NaN, SearchRowHeight, 8, null, hit.Path ?? it.Target); // 폭은 패널에 맞춘다
        Ui.OnDoubleClick(tile, () => OpenHit(g, it));
        tile.MouseRightButtonUp += (s, e) =>
        {
            e.Handled = true;
            PopupMenu.ShowAt(MouseDip(), new List<Mi>
            {
                Mi.Of("열기", () => OpenHit(g, it)),
                Mi.Of("파일 위치 열기", () => Launcher.OpenLocation(it), enabled: it.Kind != "url" || it.SourceFile != null),
            });
        };
        return tile;
    }

    /// <summary>검색 결과 열기. 결과의 폴더는 그룹 바로 아래가 아닐 수 있어, 사이 폴더를 이어서 그룹 안에서 연다.</summary>
    void OpenHit(Group g, Item it)
    {
        if (g.IsFolder && it.Kind == "folder" && Launcher.Exists(it))
        {
            if (Path.GetDirectoryName(it.Target.TrimEnd('\\')) is { } parent && g.InnerAt(parent) is { } view) { OpenInner(view, it); return; }
            Close(); // 그룹 안의 경로로 이어지지 않으면 뒤로 가기가 어긋나므로 탐색기로 연다
            Launcher.Launch(it);
            return;
        }
        Open(g, it);
    }
}
