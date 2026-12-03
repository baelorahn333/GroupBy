namespace GroupBy;

public enum TransferMode { Move, Copy }

/// <summary>폴더 그룹에 놓인 것의 처리: 건너뛰기 / 옮기기·복사 묻기 / 그대로 복사 / 바로가기 만들기</summary>
public enum DropAction { Skip, Transfer, CopyAsIs, Shortcut }

/// <summary>옮기기/복사 결과. Error는 사용자에게 그대로 보여 준다.</summary>
public record TransferResult(string Source, string Dest, bool Ok, string Error);

/// <summary>폴더 그룹의 실제 파일 작업. 덮어쓰지 않고, 실패하면 원본을 그대로 남긴다.</summary>
public static class FolderOps
{
    public const string ErrInUse = "다른 프로그램에서 사용 중입니다.";
    public const string ErrDenied = "권한이 없습니다.";
    public const string ErrMissing = "원본을 찾을 수 없습니다.";
    public const string ErrIntoItself = "폴더를 자신의 하위 폴더로 이동할 수 없습니다.";
    public const string ErrInUseOrDenied = "폴더 안의 파일이 사용 중이거나 권한이 없습니다.";
    public const string ErrHasLink = "폴더 또는 그 안에 다른 위치로 이어지는 연결(정션, 심볼릭 링크)이 있어 복사하거나 다른 드라이브로 이동할 수 없습니다.";
    public const string ErrCopyMismatch = "복사본이 원본과 달라 이동을 취소했습니다. 저장 장치를 확인하십시오.";
    public const string WarnSourceChanged = "복사하는 동안 변경된 파일이 있어 원본을 남겼습니다. 대상의 사본은 변경 전 내용입니다. 원본을 삭제하기 전에 확인하십시오.";
    public const string WarnSourceLeft = "복사는 완료되었으나 일부 원본을 삭제할 수 없습니다. 원본 폴더를 확인하십시오.";

    /// <summary>테스트에서 다른 드라이브 이동 실패를 흉내 내려고 바꿀 수 있다.</summary>
    internal static Action<string, string> DirectoryMove = Directory.Move;
    internal static Action<string> BeforeSourceDelete = _ => { };
    internal static Action<string, string> FileMove = File.Move;
    internal static Action<string> AfterFileCopy = _ => { };
    internal static bool DifferentRoots(string source, string dest) =>
        !string.Equals(Path.GetPathRoot(Path.GetFullPath(source)), Path.GetPathRoot(Path.GetFullPath(dest)), StringComparison.OrdinalIgnoreCase);
    internal static Func<string, string, bool> OtherVolume = DifferentRoots;

    /// <summary>folder 안에서 겹치지 않는 이름. a.mp4 → a (2).mp4 → a (3).mp4</summary>
    public static string UniqueName(string folder, string fileName)
    {
        if (!Exists(Path.Combine(folder, fileName))) return fileName;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        for (int n = 2; ; n++)
        {
            var candidate = $"{stem} ({n}){ext}";
            if (!Exists(Path.Combine(folder, candidate))) return candidate;
        }
    }

    public static TransferResult Transfer(string source, string destFolder, TransferMode mode, UndoLog? log)
    {
        var r = TransferAs(source, destFolder, Path.GetFileName(source.TrimEnd('\\', '/')), mode);
        if (r.Ok && mode == TransferMode.Move) log?.Add(new UndoEntry(source, r.Dest, DateTime.Now));
        return r;
    }

    /// <summary>폴더 그룹에 놓인 것을 어떻게 할지. 프로그램은 옮기면 망가지므로 바로가기만 만든다.</summary>
    public static DropAction Classify(string path, string folder, IEnumerable<string>? desktops = null)
    {
        var src = Path.GetFullPath(path).TrimEnd('\\');
        var dst = Path.GetFullPath(folder).TrimEnd('\\');
        if (src.Equals(dst, StringComparison.OrdinalIgnoreCase)) return DropAction.Skip;
        if (string.Equals(Path.GetDirectoryName(src)?.TrimEnd('\\'), dst, StringComparison.OrdinalIgnoreCase)) return DropAction.Skip; // D:\ 바로 아래도 맞춘다
        if (Directory.Exists(path)) return DropAction.Transfer;
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".exe" or ".msi" or ".bat" or ".cmd" => DropAction.Shortcut,
            // 바로 가기는 다른 곳의 것을 빼앗지 않고 복사하지만, 바탕화면에 있으면 바탕화면을 비우려고 옮긴다
            ".lnk" or ".url" => desktops != null && Storage.IsOnDesktop(src, desktops) ? DropAction.Transfer : DropAction.CopyAsIs,
            _ => DropAction.Transfer,
        };
    }

    /// <summary>새 폴더 그룹의 기본 위치: 문서\GroupBy\그룹 이름 (이미 있으면 번호를 붙인다)</summary>
    public static string NewGroupFolder(string documents, string groupName)
    {
        var parent = Path.Combine(documents, "GroupBy");
        return Path.Combine(parent, UniqueName(parent, Exporter.SafeName(groupName)));
    }

    /// <summary>
    /// 지우면 안 되는 폴더인가: 드라이브 전체, 시스템 폴더와 그 안쪽,
    /// specials(바탕화면·문서 등) 자체와 그것을 품은 폴더. specials의 안쪽 폴더는 평범한 폴더다.
    /// </summary>
    public static bool IsProtectedFolder(string path, IEnumerable<string> specials)
    {
        var p = Path.GetFullPath(path).TrimEnd('\\') + "\\";
        var root = Path.GetPathRoot(p) ?? "";
        if (p.Equals(root, StringComparison.OrdinalIgnoreCase)) return true;

        foreach (var sys in new[] { "Windows", "Program Files", "Program Files (x86)", "ProgramData" })
            if (p.StartsWith(root + sys + "\\", StringComparison.OrdinalIgnoreCase)) return true;

        return specials.Where(s => !string.IsNullOrEmpty(s))
            .Select(s => Path.GetFullPath(s).TrimEnd('\\') + "\\")
            .Any(s => s.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 놓은 곳의 폴더: 마우스 아래 항목(name)이 하위 폴더면 그 폴더, 아니면 현재 폴더.
    /// 탐색기가 확장자를 숨기면 파일 보고서.docx의 이름도 "보고서"이므로, 같은 이름의 파일이 있으면 하위 폴더로 보지 않는다.
    /// </summary>
    public static string DropTarget(string current, string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return current;
        var sub = Path.Combine(current, name);
        if (!Directory.Exists(sub)) return current;
        try
        {
            bool sameNameFile = Directory.EnumerateFiles(current, name + ".*")
                .Any(f => string.Equals(Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase));
            return sameNameFile ? current : sub;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return current; }
    }

    /// <summary>parent 안에 새 폴더를 만든다. 같은 이름이 있으면 번호를 붙여 기존 폴더와 섞지 않는다.</summary>
    public static string NewSubfolder(string parent, string name)
    {
        var path = Path.Combine(parent, UniqueName(parent, Exporter.SafeName(name)));
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>폴더 이름을 바꾼다. 같은 이름이 있으면 번호를 붙여 기존 폴더와 섞지 않는다. 대소문자만 다르면 그대로 바꾼다.</summary>
    public static TransferResult RenameFolder(string folder, string newName)
    {
        if (!Directory.Exists(folder)) return Fail(folder, ErrMissing);
        var parent = Path.GetDirectoryName(folder.TrimEnd('\\')) ?? "";
        var current = Path.GetFileName(folder.TrimEnd('\\'));
        var safe = Exporter.SafeName(newName);
        if (safe == current) return new TransferResult(folder, folder, true, "");
        var name = string.Equals(safe, current, StringComparison.OrdinalIgnoreCase) ? safe : UniqueName(parent, safe);
        var dest = Path.Combine(parent, name);
        try
        {
            DirectoryMove(folder, dest);
            return new TransferResult(folder, dest, true, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Fail(folder, Message(e)); }
    }

    /// <summary>경로의 마지막 세 조각: OneDrive › 바탕 화면 › 영화</summary>
    public static string Trail(string path)
    {
        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" › ", parts.TakeLast(3));
    }

    /// <summary>바로 아래 항목. 숨김·시스템 제외, 폴더 먼저, 이름순.</summary>
    public static IReadOnlyList<string> List(string folder)
    {
        if (!Directory.Exists(folder)) return Array.Empty<string>();
        bool Visible(string p) => (File.GetAttributes(p) & (FileAttributes.Hidden | FileAttributes.System)) == 0;
        var cmp = StringComparer.CurrentCultureIgnoreCase;
        try
        {
            var dirs = Directory.GetDirectories(folder).Where(Visible).OrderBy(Path.GetFileName, cmp);
            var files = Directory.GetFiles(folder).Where(Visible).OrderBy(Path.GetFileName, cmp);
            return dirs.Concat(files).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    /// <summary>폴더 내용을 읽을 수 있는가. List는 못 읽으면 빈 목록을 돌려주므로 빈 폴더와 구분할 때 쓴다.</summary>
    public static bool CanRead(string folder)
    {
        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator();
            entries.MoveNext();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static TransferResult TransferAs(string source, string destFolder, string desiredName, TransferMode mode)
    {
        bool isDir = Directory.Exists(source);
        if (!isDir && !File.Exists(source)) return Fail(source, ErrMissing);

        var fullSrc = Path.GetFullPath(source).TrimEnd('\\') + "\\";
        if (isDir && (Path.GetFullPath(destFolder).TrimEnd('\\') + "\\").StartsWith(fullSrc, StringComparison.OrdinalIgnoreCase))
            return Fail(source, ErrIntoItself);

        try
        {
            Directory.CreateDirectory(destFolder);
            var dest = Path.Combine(destFolder, UniqueName(destFolder, desiredName));

            // 옮길 때만 사용 중인지 본다. 복사는 열려 있는 파일도 대개 가능하다.
            if (mode == TransferMode.Move && AllFiles(source, isDir).Any(IsLocked)) return Fail(source, ErrInUse);

            var warning = "";
            if (isDir) warning = MoveOrCopyDirectory(source, dest, mode);
            else
            {
                warning = MoveOrCopyFile(source, dest, mode);
                if (warning.Length == 0 && mode == TransferMode.Move && File.Exists(source)) warning = WarnSourceLeft;
            }
            return new TransferResult(source, dest, true, warning);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Fail(source, Message(e));
        }
    }

    static string MoveOrCopyFile(string source, string dest, TransferMode mode)
    {
        if (mode == TransferMode.Copy) { File.Copy(source, dest); return ""; }
        if (OtherVolume(source, dest)) return MoveFileAcrossVolumes(source, dest);
        FileMove(source, dest);
        return "";
    }

    /// <summary>다른 드라이브로: 복사하고 확인한 뒤에만 원본을 지운다.</summary>
    static string MoveFileAcrossVolumes(string source, string dest)
    {
        var before = CopyVerified(source, dest);
        try
        {
            BeforeSourceDelete(source);
            if (!File.Exists(source)) return ""; // 그 사이에 사라졌다
            if (Snapshot(source) != before) return ChangedWarning(new[] { source });
            if ((File.GetAttributes(source) & FileAttributes.ReadOnly) != 0) File.SetAttributes(source, FileAttributes.Normal);
            File.Delete(source);
            return "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return WarnSourceLeft; }
    }

    static void TryDeleteCopy(string dest)
    {
        try
        {
            if (!File.Exists(dest)) return;
            File.SetAttributes(dest, FileAttributes.Normal);
            File.Delete(dest);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>복사해서 저장 장치까지 쓰고 내용을 비교한다. 복사 전 원본 상태를 돌려준다. 복사하는 동안 원본이 바뀐 것은 지울 때 가려낸다.</summary>
    static CopiedFile CopyVerified(string source, string dest)
    {
        var before = Snapshot(source);
        File.Copy(source, dest); // 실패하면 만들어진 것이 없으므로 그 전에 있던 파일을 지우지 않는다
        try
        {
            AfterFileCopy(dest);
            FlushToDevice(dest);
            if (!SameContent(source, dest) && Snapshot(source) == before) throw new CopyMismatchException();
        }
        catch
        {
            TryDeleteCopy(dest);
            throw;
        }
        return before;
    }

    static void FlushToDevice(string file)
    {
        var attributes = File.GetAttributes(file);
        bool readOnly = (attributes & FileAttributes.ReadOnly) != 0;
        if (readOnly) File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            s.Flush(true);
        }
        finally
        {
            if (readOnly) File.SetAttributes(file, attributes);
        }
    }

    /// <summary>원본과 복사본을 비교한다. 복사본은 Windows 캐시를 거치지 않고 저장 장치에서 다시 읽는다.</summary>
    static bool SameContent(string source, string copy)
    {
        const FileShare Share = FileShare.ReadWrite | FileShare.Delete;
        const FileOptions NoBuffering = (FileOptions)0x20000000;
        using var x = new FileStream(source, FileMode.Open, FileAccess.Read, Share, 1, FileOptions.SequentialScan);
        long length = x.Length;
        if (length != new FileInfo(copy).Length) return false;
        if (length == 0) return true;
        try
        {
            using var device = File.OpenHandle(copy, FileMode.Open, FileAccess.Read, Share, NoBuffering);
            return SameAsDevice(x, device, length);
        }
        catch (IOException e) when ((e.HResult & 0xFFFF) is 1 or 87) // 캐시 없이 읽기를 지원하지 않는 장치
        {
            x.Position = 0;
            using var y = new FileStream(copy, FileMode.Open, FileAccess.Read, Share, 1, FileOptions.SequentialScan);
            return SameAsStream(x, y, length);
        }
    }

    static bool SameAsDevice(FileStream source, Microsoft.Win32.SafeHandles.SafeFileHandle device, long length)
    {
        const int Sector = 4096; // 캐시 없이 읽을 때 버퍼는 섹터 경계에 맞아야 한다
        int size = (int)Math.Min(1 << 20, (length + Sector - 1) / Sector * Sector);
        var raw = GC.AllocateUninitializedArray<byte>(size + Sector, pinned: true);
        long address = System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(raw, 0).ToInt64();
        var aligned = raw.AsSpan((int)((Sector - address % Sector) % Sector), size);
        var expected = new byte[size];
        for (long position = 0; position < length;)
        {
            int n = RandomAccess.Read(device, aligned, position);
            if (n == 0 || source.ReadAtLeast(expected.AsSpan(0, n), n, throwOnEndOfStream: false) != n) return false;
            if (!expected.AsSpan(0, n).SequenceEqual(aligned[..n])) return false;
            position += n;
        }
        return true;
    }

    static bool SameAsStream(FileStream a, FileStream b, long length)
    {
        var ba = new byte[(int)Math.Min(1 << 20, length)];
        var bb = new byte[ba.Length];
        while (true)
        {
            int n = a.ReadAtLeast(ba, ba.Length, throwOnEndOfStream: false);
            if (n == 0) return true;
            if (b.ReadAtLeast(bb, n, throwOnEndOfStream: false) != n) return false;
            if (!ba.AsSpan(0, n).SequenceEqual(bb.AsSpan(0, n))) return false;
        }
    }

    static string ChangedWarning(IReadOnlyCollection<string> changed)
    {
        var names = string.Join(", ", changed.Take(3).Select(Path.GetFileName));
        return $"{WarnSourceChanged}\n{names}{(changed.Count > 3 ? $" 외 {changed.Count - 3}개" : "")}";
    }

    /// <summary>이동 결과에 남은 원본이 있다는 경고인가.</summary>
    public static bool IsSourceLeft(string error) => error == WarnSourceLeft || error.StartsWith(WarnSourceChanged, StringComparison.Ordinal);

    /// <summary>복사 후 원본을 다 지우지 못했으면 그 경고를 돌려준다 (파일은 대상에 모두 있다). 문제가 없으면 빈 문자열.</summary>
    static string MoveOrCopyDirectory(string source, string dest, TransferMode mode)
    {
        if (mode == TransferMode.Move)
        {
            try { DirectoryMove(source, dest); return ""; }
            catch (IOException e) when (IsOtherVolume(e, source, dest)) { /* 복사 후 삭제 */ }
        }

        // 연결을 따라 복사한 뒤 지우면 선택하지 않은 폴더의 파일이 지워지고, 자기 자신을 가리키면 끝나지 않는다
        if (ContainsLink(source)) throw new LinkInsideException();

        var copiedFiles = new List<CopiedFile>();
        var copiedDirs = new List<string>();
        try { CopyDirectory(source, dest, copiedFiles, copiedDirs, verify: mode == TransferMode.Move); }
        catch
        {
            try { DeleteTree(dest); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
        if (mode == TransferMode.Copy) return "";

        try
        {
            BeforeSourceDelete(source);
            var changed = new List<string>();
            bool all = DeleteCopied(copiedFiles, copiedDirs, changed);
            if (changed.Count > 0) return ChangedWarning(changed);
            return all ? "" : WarnSourceLeft;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return WarnSourceLeft; }
    }

    /// <summary>드라이브가 달라서 난 오류인가. 다른 오류는 복사로 넘어가지 않고 그대로 알린다.</summary>
    static bool IsOtherVolume(IOException e, string source, string dest) =>
        (e.HResult & 0xFFFF) == 17 // ERROR_NOT_SAME_DEVICE
        || !string.Equals(Path.GetPathRoot(Path.GetFullPath(source)), Path.GetPathRoot(Path.GetFullPath(dest)), StringComparison.OrdinalIgnoreCase);

    /// <summary>읽기 전용 표시를 풀고 폴더를 통째로 지운다.</summary>
    internal static void DeleteTree(string folder)
    {
        foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            if ((File.GetAttributes(f) & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(folder, true);
    }

    /// <summary>복사하기 직전의 파일 상태. 지우기 전에 달라졌는지 비교한다.</summary>
    readonly record struct CopiedFile(string Path, long Length, DateTime WrittenUtc);

    sealed class LinkInsideException : IOException { }
    sealed class CopyMismatchException : IOException { }

    static CopiedFile Snapshot(string file)
    {
        var info = new FileInfo(file);
        return new CopiedFile(file, info.Length, info.LastWriteTimeUtc);
    }

    /// <summary>복사한 것만 원본에서 지운다. 복사하는 동안 새로 들어오거나 고친 파일은 남긴다. 모두 지웠으면 true.</summary>
    static bool DeleteCopied(List<CopiedFile> files, List<string> dirs, List<string> changed)
    {
        bool all = true;
        foreach (var copied in files)
        {
            var f = copied.Path;
            try
            {
                if (!File.Exists(f)) continue; // 복사하는 동안 사라졌다
                if (Snapshot(f) != copied) { changed.Add(f); all = false; continue; }
                if ((File.GetAttributes(f) & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, FileAttributes.Normal);
                File.Delete(f);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { all = false; }
        }
        foreach (var d in Enumerable.Reverse(dirs)) // 안쪽 폴더부터
        {
            try { Directory.Delete(d, false); } // 비어 있을 때만 지워진다
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { all = false; }
        }
        return all;
    }

    /// <summary>복사한 파일과 폴더를 기록한다. 원본을 지울 때 복사한 것만 지우려고.</summary>
    static void CopyDirectory(string source, string dest, List<CopiedFile> files, List<string> dirs, bool verify)
    {
        Directory.CreateDirectory(dest);
        dirs.Add(source);
        foreach (var f in Directory.GetFiles(source))
        {
            var to = Path.Combine(dest, Path.GetFileName(f));
            if (verify) files.Add(CopyVerified(f, to));
            else
            {
                files.Add(Snapshot(f));
                File.Copy(f, to);
            }
        }
        foreach (var d in Directory.GetDirectories(source)) CopyDirectory(d, Path.Combine(dest, Path.GetFileName(d)), files, dirs, verify);
    }

    static IEnumerable<string> AllFiles(string source, bool isDir) => isDir ? FilesNotThroughLinks(source) : new[] { source };

    /// <summary>폴더 안의 파일. 연결 너머의 파일은 옮겨지지 않으므로 뺀다.</summary>
    static IEnumerable<string> FilesNotThroughLinks(string dir)
    {
        if (IsLink(new DirectoryInfo(dir))) yield break;
        foreach (var f in Directory.GetFiles(dir)) yield return f;
        foreach (var d in Directory.GetDirectories(dir))
            foreach (var f in FilesNotThroughLinks(d)) yield return f;
    }

    /// <summary>폴더 자체나 그 안에 연결(정션, 심볼릭 링크)이 있는가. OneDrive 파일은 연결이 아니다.</summary>
    static bool ContainsLink(string dir)
    {
        if (IsLink(new DirectoryInfo(dir))) return true;
        return Directory.GetFiles(dir).Any(f => IsLink(new FileInfo(f))) || Directory.GetDirectories(dir).Any(ContainsLink);
    }

    static bool IsLink(FileSystemInfo info) => info.LinkTarget != null;

    static bool IsLocked(string file)
    {
        try { using var _ = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None); return false; }
        catch (IOException e) when (IsSharing(e)) { return true; }
        catch (UnauthorizedAccessException) { return false; } // 권한 문제는 실제 작업에서 알려 준다
    }

    static bool IsSharing(IOException e) => (e.HResult & 0xFFFF) is 32 or 33; // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION

    static string Message(Exception e) => e switch
    {
        FileNotFoundException or DirectoryNotFoundException => ErrMissing,
        LinkInsideException => ErrHasLink,
        CopyMismatchException => ErrCopyMismatch,
        UnauthorizedAccessException => ErrDenied,
        IOException io when IsSharing(io) => ErrInUse,
        IOException io when (io.HResult & 0xFFFF) == 5 => ErrInUseOrDenied, // 폴더 안의 파일이 열려 있으면 이렇게 실패한다
        _ => e.Message,
    };

    static TransferResult Fail(string source, string error) => new(source, "", false, error);

    static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);
}
