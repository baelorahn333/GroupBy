namespace GroupBy;

/// <summary>마우스 아래 화면 요소 하나. IsItem은 목록의 항목(파일·폴더 아이콘)인지.</summary>
public record DropNode(bool IsItem, string ClassName, string? Name);

/// <summary>탐색기에 놓은 위치 해석. 확실하지 않으면 거절한다 (파일이 엉뚱한 폴더로 가지 않게).</summary>
public static class DropResolve
{
    /// <summary>탐색기의 파일 목록과 바탕화면 아이콘 목록</summary>
    static bool IsFileList(string className) => className is "UIItemsView" or "SysListView32";

    /// <summary>
    /// 놓은 곳이 파일 목록 안이면 true. 항목 위면 itemName에 그 이름이, 빈 곳이면 null이 들어간다.
    /// 탐색 창·주소 표시줄·도구 모음처럼 파일 목록 밖이면 false.
    /// </summary>
    public static bool TryFindItem(IEnumerable<DropNode> chainFromLeaf, out string? itemName)
    {
        itemName = null;
        DropNode? item = null;
        foreach (var node in chainFromLeaf)
        {
            if (IsFileList(node.ClassName))
            {
                itemName = item?.Name;
                return true;
            }
            if (node.IsItem) item ??= node;
        }
        return false;
    }

    /// <summary>창에 탭이 여럿이면 활성 탭의 폴더만 믿는다. 활성 탭을 모르거나 일반 폴더가 아니면 null.</summary>
    public static string? ActiveTabPath(IReadOnlyList<(long Tab, string? Path)> tabs, long activeTab)
    {
        if (tabs.Count == 1) return tabs[0].Path;
        foreach (var t in tabs)
            if (t.Tab == activeTab) return t.Path;
        return null;
    }
}
