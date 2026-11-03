namespace GroupBy;

/// <summary>패널에서 다른 폴더로 끌어낼 때 무엇을 건넬지: 원본 그대로 / 사이트는 .url 파일 / 프로그램은 바로가기</summary>
public enum DragOutKind { AsIs, UrlFile, Shortcut }

public static class DragOut
{
    /// <summary>끌어낼 때 임시 폴더에 만든 파일인가 (사이트 .url, 프로그램 바로 가기)</summary>
    public static bool IsTemp(string path, string tempDir) =>
        path.StartsWith(tempDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    public static DragOutKind Classify(Item it)
    {
        if (it.Kind == "url") return DragOutKind.UrlFile;
        if (it.Kind == "app" && Path.GetExtension(it.Target).ToLowerInvariant() is ".exe" or ".msi" or ".bat" or ".cmd")
            return DragOutKind.Shortcut;
        return DragOutKind.AsIs;
    }
}
