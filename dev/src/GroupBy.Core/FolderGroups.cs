namespace GroupBy;

/// <summary>끌어다 놓은 폴더로 폴더 그룹을 만든다. 폴더는 옮기지 않고 연결만 한다.</summary>
public static class FolderGroups
{
    public static bool ContainsFolder(IEnumerable<string> paths) => paths.Any(Directory.Exists);

    /// <summary>폴더마다 새 폴더 그룹을 만든다. 파일은 무시하고, 이미 연결된 폴더는 그 그룹 이름을 돌려준다.</summary>
    public static (List<Group> Added, List<string> AlreadyLinked) FromPaths(IEnumerable<string> paths, IEnumerable<Group> existing)
    {
        var added = new List<Group>();
        var linked = new List<string>();
        var known = existing.Where(g => g.IsFolder).ToList();
        foreach (var p in paths.Where(Directory.Exists))
        {
            var key = Key(p);
            if (known.FirstOrDefault(g => Key(g.FolderPath).Equals(key, StringComparison.OrdinalIgnoreCase)) is { } g)
            {
                if (!added.Contains(g)) linked.Add(g.Name);
                continue;
            }
            var name = Path.GetFileName(p.TrimEnd('\\', '/'));
            var group = new Group { Name = string.IsNullOrEmpty(name) ? p : name, Kind = "folder", FolderPath = p };
            added.Add(group);
            known.Add(group);
        }
        return (added, linked);
    }

    static string Key(string path) => Path.GetFullPath(path).TrimEnd('\\', '/');
}
