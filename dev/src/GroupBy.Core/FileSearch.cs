using System.Text;

namespace GroupBy;

/// <summary>검색 결과 하나. 폴더 그룹이면 Path, 옛 목록 그룹이면 Item이 있다.</summary>
public record SearchHit(Group Group, string? Path, Item? Item);

/// <summary>그룹 안의 파일·폴더·항목을 이름으로 찾는다. 읽기만 한다.</summary>
public static class FileSearch
{
    public const int MaxHits = 100;

    /// <summary>그룹 안을 읽는 방식 (검색과 "폴더로 이동" 목록이 같이 쓴다)</summary>
    internal static readonly EnumerationOptions Listing = new()
    {
        IgnoreInaccessible = true, // 권한이 없는 폴더는 건너뛴다
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    static string[] Words(string query) =>
        Nfc(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>자모가 나뉜 한글 이름도 찾게 맞춘다. 윈도우는 깨진 유니코드 이름도 허용하므로 그때는 그대로 쓴다.</summary>
    static string Nfc(string s)
    {
        try { return s.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException) { return s; }
    }

    /// <summary>띄어 쓴 낱말이 이름에 모두 들어 있으면 true. 대소문자는 구분하지 않는다.</summary>
    public static bool Matches(string name, string query)
    {
        var words = Words(query);
        return words.Length > 0 && MatchesAll(name, words);
    }

    static bool MatchesAll(string name, string[] words)
    {
        var n = Nfc(name);
        return words.All(w => n.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>얕은 위치부터 찾아 하나씩 돌려준다. MaxHits개를 찾거나 취소되면 멈춘다.</summary>
    public static IEnumerable<SearchHit> Find(IEnumerable<Group> groups, string query, CancellationToken ct = default)
    {
        var words = Words(query);
        if (words.Length == 0) yield break;

        var list = groups.Where(g => !g.IsFolder || !string.IsNullOrWhiteSpace(g.FolderPath)).ToList();
        var roots = new HashSet<string>(list.Where(g => g.IsFolder).Select(g => Normal(g.FolderPath)), StringComparer.OrdinalIgnoreCase);
        var walked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int count = 0;

        foreach (var g in list)
        {
            if (g.IsFolder)
            {
                var root = Normal(g.FolderPath);
                if (!walked.Add(root)) continue; // 두 그룹이 같은 폴더를 가리키면 한 번만

                var queue = new Queue<string>();
                queue.Enqueue(root);
                while (queue.Count > 0)
                {
                    if (ct.IsCancellationRequested) yield break;
                    var (dirs, files) = Read(queue.Dequeue());
                    foreach (var path in dirs.Concat(files))
                    {
                        if (ct.IsCancellationRequested) yield break;
                        if (!MatchesAll(Path.GetFileName(path), words)) continue;
                        yield return new SearchHit(g, path, null);
                        if (++count >= MaxHits) yield break;
                    }
                    foreach (var d in dirs)
                        if (!roots.Contains(Normal(d)) && !IsLink(d)) queue.Enqueue(d); // 다른 그룹 폴더는 그 그룹에서 찾는다
                }
            }
            else
            {
                foreach (var it in g.Items)
                {
                    if (ct.IsCancellationRequested) yield break;
                    if (!MatchesAll(it.Name, words)) continue;
                    yield return new SearchHit(g, null, it);
                    if (++count >= MaxHits) yield break;
                }
            }
        }
    }

    /// <summary>결과가 있는 곳: 그룹 이름 › 안쪽 폴더</summary>
    public static string Where(SearchHit hit)
    {
        if (hit.Path == null) return hit.Group.Name;
        var parent = Path.GetDirectoryName(hit.Path) ?? "";
        var inner = Path.GetRelativePath(hit.Group.FolderPath, parent);
        return inner == "." ? hit.Group.Name : hit.Group.Name + " › " + inner.Replace("\\", " › ");
    }

    static string Normal(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        return full == root ? full : full.TrimEnd('\\');
    }

    static (string[] Dirs, string[] Files) Read(string dir)
    {
        try
        {
            var cmp = StringComparer.CurrentCultureIgnoreCase;
            var dirs = Directory.GetDirectories(dir, "*", Listing);
            var files = Directory.GetFiles(dir, "*", Listing);
            Array.Sort(dirs, cmp);
            Array.Sort(files, cmp);
            return (dirs, files);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (Array.Empty<string>(), Array.Empty<string>()); // 없는 폴더, 빠진 USB 등
        }
    }

    /// <summary>바로 가기 연결(정션·심볼릭 링크)은 들어가지 않는다. 자기 자신을 가리키면 끝나지 않기 때문이다.</summary>
    internal static bool IsLink(string dir)
    {
        try { return new DirectoryInfo(dir).LinkTarget != null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }
}
