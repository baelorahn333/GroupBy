namespace GroupBy;

/// <summary>그룹 목록에서 끌어서 순서 바꾸기.</summary>
public static class GroupOrder
{
    /// <summary>fromId 그룹을 toId 그룹의 자리로 옮긴다. toId가 없으면 맨 뒤로. 바뀌지 않으면 false.</summary>
    public static bool Move(List<Group> groups, string fromId, string? toId)
    {
        if (fromId == toId) return false;
        var from = groups.FindIndex(g => g.Id == fromId);
        if (from < 0) return false;
        var to = toId == null ? groups.Count - 1 : groups.FindIndex(g => g.Id == toId);
        if (to < 0 || to == from) return false;
        var g = groups[from];
        groups.RemoveAt(from);
        groups.Insert(to, g);
        return true;
    }
}

/// <summary>폴더 그룹의 아이콘 순서. 파일은 건드리지 않고 설정에 파일 이름만 기억한다.</summary>
public static class ItemOrder
{
    /// <summary>기억한 순서대로 앞에 놓고, 새 파일은 원래 순서대로 뒤에 놓는다. 사라진 파일은 무시한다.</summary>
    public static List<string> Sort(IEnumerable<string> paths, IReadOnlyList<string>? saved)
    {
        var list = paths.ToList();
        if (saved == null || saved.Count == 0) return list;
        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < saved.Count; i++) rank.TryAdd(saved[i], i);
        int Rank(string p) => rank.TryGetValue(Path.GetFileName(p), out var r) ? r : int.MaxValue;
        return list.OrderBy(Rank).ToList(); // 순서가 같으면 원래 순서를 유지한다
    }

    /// <summary>from을 to의 자리로 옮긴다. 바뀌지 않으면 false.</summary>
    public static bool Move(List<string> paths, string from, string to)
    {
        int a = paths.FindIndex(p => string.Equals(p, from, StringComparison.OrdinalIgnoreCase));
        int b = paths.FindIndex(p => string.Equals(p, to, StringComparison.OrdinalIgnoreCase));
        if (a < 0 || b < 0 || a == b) return false;
        var moving = paths[a];
        paths.RemoveAt(a);
        paths.Insert(b, moving);
        return true;
    }

    /// <summary>from을 target 바로 앞(after면 바로 뒤)으로 옮긴다. 끄는 동안 보이는 세로 막대 자리와 같다. 바뀌지 않으면 false.</summary>
    public static bool MoveNear(List<string> paths, string from, string target, bool after)
    {
        int a = paths.FindIndex(p => string.Equals(p, from, StringComparison.OrdinalIgnoreCase));
        if (a < 0 || string.Equals(from, target, StringComparison.OrdinalIgnoreCase)) return false;
        var before = paths.ToList();
        var moving = paths[a];
        paths.RemoveAt(a);
        int b = paths.FindIndex(p => string.Equals(p, target, StringComparison.OrdinalIgnoreCase));
        if (b < 0) { paths.Insert(a, moving); return false; }
        paths.Insert(after ? b + 1 : b, moving);
        return !paths.SequenceEqual(before);
    }

    /// <summary>저장할 파일 이름들. 폴더 이름이 바뀌어도 순서가 유지된다.</summary>
    public static List<string> Names(IEnumerable<string> paths) => paths.Select(p => Path.GetFileName(p)).ToList();
}

/// <summary>그룹 칸에 보여 줄 사진. 원본을 옮기거나 지워도 괜찮도록 사본을 둔다.</summary>
public static class Covers
{
    static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".heif", ".tif", ".tiff" };

    /// <summary>어느 그룹도 쓰지 않는 사본을 지운다 (끌어낸 그룹의 사진은 실행 취소가 끝날 때까지 남겨 둔다).</summary>
    public static void Cleanup(Config cfg, string coversDir)
    {
        if (!Directory.Exists(coversDir)) return;
        var used = cfg.Groups.Select(g => g.CoverImage).Where(c => c != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(coversDir).Where(f => !used.Contains(f))) Remove(f, coversDir);
    }

    public static bool IsGif(string path) => string.Equals(Path.GetExtension(path), ".gif", StringComparison.OrdinalIgnoreCase);

    /// <summary>GIF 한 장면의 표시 시간. 0.01초 이하로 적힌 파일은 브라우저처럼 0.1초로 본다.</summary>
    public static int GifDelayMs(int hundredths) => hundredths <= 1 ? 100 : hundredths * 10;

    public static bool IsImage(string path) => ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>사진을 covers 폴더로 복사하고 사본 경로를 돌려준다.</summary>
    public static string Install(string source, string coversDir, string groupId)
    {
        Directory.CreateDirectory(coversDir);
        var dest = Path.Combine(coversDir, FolderOps.UniqueName(coversDir, groupId + Path.GetExtension(source)));
        File.Copy(source, dest);
        return dest;
    }

    /// <summary>쓰지 않게 된 사본을 지운다. covers 폴더 밖의 파일은 절대 지우지 않는다.</summary>
    public static void Remove(string? cover, string coversDir)
    {
        if (string.IsNullOrEmpty(cover) || !string.Equals(Path.GetDirectoryName(cover), coversDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        try { File.Delete(cover); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
