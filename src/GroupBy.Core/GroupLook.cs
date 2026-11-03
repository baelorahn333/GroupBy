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
