namespace GroupBy;

/// <summary>그룹을 탐색기·바탕화면에 놓았을 때 고를 수 있는 것</summary>
public enum GroupOutChoice { Refuse, CopyOnly, MoveOrCopy }

/// <summary>그룹을 그룹바이 밖으로 끌어내기.</summary>
public static class GroupOut
{
    /// <summary>자기 안쪽에는 놓을 수 없고, 이미 있는 위치나 보호된 폴더는 복사만 할 수 있다.</summary>
    public static GroupOutChoice ChoiceFor(string groupFolder, string target, bool isProtected)
    {
        var folder = Path.GetFullPath(groupFolder).TrimEnd('\\');
        var dest = Path.GetFullPath(target).TrimEnd('\\');
        if (dest.Equals(folder, StringComparison.OrdinalIgnoreCase) || dest.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase))
            return GroupOutChoice.Refuse;
        bool sameParent = string.Equals(Path.GetDirectoryName(folder)?.TrimEnd('\\'), dest, StringComparison.OrdinalIgnoreCase);
        return sameParent || isProtected ? GroupOutChoice.CopyOnly : GroupOutChoice.MoveOrCopy;
    }

    /// <summary>이 그룹 폴더 안에 저장소나 다른 그룹 폴더가 있는가 (옮기면 함께 끊어진다)</summary>
    /// <summary>folder가 저장소이거나 그룹 폴더이거나 그런 폴더를 품고 있는가. 옮기면 그 그룹이 끊어진다.</summary>
    public static bool HoldsGroups(Config cfg, string folder) =>
        (cfg.StoragePath.Length > 0 && Storage.IsSameOrInside(cfg.StoragePath, folder))
        || cfg.Groups.Any(o => o.IsFolder && o.FolderPath.Length > 0 && Storage.IsSameOrInside(o.FolderPath, folder));

    public static bool ContainsOthers(Config cfg, Group g) =>
        (cfg.StoragePath.Length > 0 && Storage.IsSameOrInside(cfg.StoragePath, g.FolderPath))
        || cfg.Groups.Any(o => o != g && o.IsFolder && Storage.IsSameOrInside(o.FolderPath, g.FolderPath));

    /// <summary>실행 취소: 그룹을 원래 자리에 다시 넣는다. 사진과 배열은 그룹에 그대로 남아 있다.</summary>
    public static void Restore(Config cfg, Group g, int index, string folderPath)
    {
        g.FolderPath = folderPath;
        cfg.Groups.Insert(Math.Clamp(index, 0, cfg.Groups.Count), g);
    }
}
