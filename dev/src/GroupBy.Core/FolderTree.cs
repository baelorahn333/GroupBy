namespace GroupBy;

/// <summary>우클릭 "폴더로 이동"에 보여 줄 그룹 안 폴더들. 읽기만 한다.</summary>
public static class FolderTree
{
    public const int MaxTargets = 30, MaxDepth = 4;

    /// <summary>
    /// item을 옮길 수 있는 폴더: 그룹 폴더(맨 위)와 그 안의 폴더들, 얕은 것부터 이름순.
    /// item이 지금 있는 폴더, item 자신과 그 안쪽, 연결(정션·심볼릭 링크)은 뺀다. 많으면 max개까지.
    /// </summary>
    public static List<string> MoveTargets(string root, string item, int max = MaxTargets)
    {
        var result = new List<string>();
        var here = Normal(Path.GetDirectoryName(Normal(item)) ?? "");
        var self = Normal(item);
        bool Excluded(string d) => Same(d, here) || Same(d, self) || Normal(d).StartsWith(self + "\\", StringComparison.OrdinalIgnoreCase);

        var level = new List<string> { Normal(root) };
        for (int depth = 0; depth <= MaxDepth && level.Count > 0; depth++)
        {
            var next = new List<string>();
            foreach (var d in level)
            {
                if (!Excluded(d))
                {
                    result.Add(d);
                    if (result.Count >= max) return result;
                }
                if (Same(d, self)) continue; // 자기 안으로는 옮길 수 없다
                next.AddRange(Children(d));
            }
            level = next;
        }
        return result;
    }

    /// <summary>메뉴에 보일 이름: 맨 위는 그룹 이름, 안쪽은 "여행 사진 › 제주"</summary>
    public static string Label(string root, string folder, string groupName)
    {
        var rel = Path.GetRelativePath(root, folder);
        return rel == "." ? $"{groupName} (맨 위)" : rel.Replace("\\", " › ");
    }

    static IEnumerable<string> Children(string dir)
    {
        try
        {
            var dirs = Directory.GetDirectories(dir, "*", FileSearch.Listing);
            Array.Sort(dirs, StringComparer.CurrentCultureIgnoreCase);
            return dirs.Where(d => !FileSearch.IsLink(d)); // 연결은 다른 곳을 가리키므로 넣지 않는다
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    static string Normal(string p) => p.Length > 3 ? p.TrimEnd('\\') : p;
    static bool Same(string a, string b) => string.Equals(Normal(a), Normal(b), StringComparison.OrdinalIgnoreCase);
}
