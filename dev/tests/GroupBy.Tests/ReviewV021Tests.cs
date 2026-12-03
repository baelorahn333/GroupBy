using System.Diagnostics;
using Xunit;

namespace GroupBy.Tests;

/// <summary>v0.2 이후 코드 검토에서 나온 문제들.</summary>
[Collection("FolderOps")]
public class ReviewV021Tests : IDisposable
{
    static IOException NotSameDevice() => new("다른 드라이브", unchecked((int)0x80070011));

    readonly string _root = Path.Combine(Path.GetTempPath(), "GroupByTest_" + Guid.NewGuid().ToString("N"));
    readonly List<string> _links = new();

    public ReviewV021Tests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        FolderOps.DirectoryMove = Directory.Move;
        FolderOps.BeforeSourceDelete = _ => { };
        FolderOps.FileMove = File.Move;
        foreach (var l in _links) if (Directory.Exists(l)) Directory.Delete(l); // 연결만 지운다
        Directory.Delete(_root, true);
    }

    string Dir(string relative) => Directory.CreateDirectory(Path.Combine(_root, relative)).FullName;

    string Touch(string relative, string text = "내용")
    {
        var p = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
        return p;
    }

    void Junction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true })!;
        p.WaitForExit();
        Assert.True(Directory.Exists(link));
        _links.Add(link);
    }

    // ───────── 연결(정션)이 든 폴더 ─────────
    [Fact]
    public void CrossDriveMove_WithJunctionInside_Refused_OutsideFilesSafe()
    {
        var outside = Touch(@"바깥\소중한 파일.txt");
        var src = Dir("옮길 폴더");
        var mine = Touch(@"옮길 폴더\내 파일.txt");
        Junction(Path.Combine(src, "연결"), Path.Combine(_root, "바깥"));
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();

        var r = FolderOps.Transfer(src, Dir("USB"), TransferMode.Move, null);

        Assert.False(r.Ok);
        Assert.Equal(FolderOps.ErrHasLink, r.Error);
        Assert.True(File.Exists(outside));
        Assert.True(File.Exists(mine));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_root, "USB")));
    }

    [Fact]
    public void CrossDriveMove_SourceIsJunction_Refused()
    {
        var outside = Touch(@"바깥\소중한 파일.txt");
        var link = Path.Combine(_root, "연결 그룹");
        Junction(link, Path.Combine(_root, "바깥"));
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();

        var r = FolderOps.Transfer(link, Dir("USB"), TransferMode.Move, null);

        Assert.Equal(FolderOps.ErrHasLink, r.Error);
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void Copy_WithJunctionLoop_Refused_DoesNotRunForever()
    {
        var src = Dir("옮길 폴더");
        Touch(@"옮길 폴더\내 파일.txt");
        Junction(Path.Combine(src, "되돌아가는 연결"), src);

        var r = FolderOps.Transfer(src, Dir("USB"), TransferMode.Copy, null);

        Assert.Equal(FolderOps.ErrHasLink, r.Error);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_root, "USB")));
    }

    [Fact]
    public void SameDriveMove_WithJunctionLoop_MovesFolderAndKeepsLink()
    {
        var src = Dir("옮길 폴더");
        Touch(@"옮길 폴더\내 파일.txt");
        Junction(Path.Combine(src, "되돌아가는 연결"), src);

        var r = FolderOps.Transfer(src, Dir("저장소"), TransferMode.Move, null);

        Assert.True(r.Ok, r.Error);
        Assert.True(File.Exists(Path.Combine(r.Dest, "내 파일.txt")));
        _links.Add(Path.Combine(r.Dest, "되돌아가는 연결"));
    }

    [Fact]
    public void Move_LockedFileBehindJunction_DoesNotBlock()
    {
        var target = Touch(@"바깥\열린 파일.txt");
        var src = Dir("옮길 폴더");
        Junction(Path.Combine(src, "연결"), Path.Combine(_root, "바깥"));
        using var open = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None);

        var r = FolderOps.Transfer(src, Dir("저장소"), TransferMode.Move, null);

        Assert.True(r.Ok, r.Error); // 연결만 옮겨지므로 연결 너머의 파일은 상관없다
        _links.Add(Path.Combine(r.Dest, "연결"));
    }

    // ───────── 복사하는 동안 고친 파일 ─────────
    [Fact]
    public void CrossDriveMove_FileEditedDuringCopy_IsKept()
    {
        var src = Dir("옮길 폴더");
        var edited = Touch(@"옮길 폴더\보고서.docx", "처음");
        var other = Touch(@"옮길 폴더\다른 파일.txt");
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();
        FolderOps.BeforeSourceDelete = _ =>
        {
            File.WriteAllText(edited, "복사 뒤에 고친 내용");
        };

        var r = FolderOps.Transfer(src, Dir("USB"), TransferMode.Move, null);

        Assert.True(r.Ok, r.Error);
        Assert.StartsWith(FolderOps.WarnSourceChanged, r.Error); // 남은 원본이 최신이므로 단순 중복처럼 알리면 안 된다
        Assert.Contains("보고서.docx", r.Error);
        Assert.Equal("복사 뒤에 고친 내용", File.ReadAllText(edited));
        Assert.False(File.Exists(other));
        Assert.Equal("처음", File.ReadAllText(Path.Combine(r.Dest, "보고서.docx")));
    }

    [Fact]
    public void CrossDriveMove_FileDeletedDuringCopy_NoFalseWarning()
    {
        var src = Dir("옮길 폴더");
        var gone = Touch(@"옮길 폴더\지워질 파일.txt");
        Touch(@"옮길 폴더\다른 파일.txt");
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();
        FolderOps.BeforeSourceDelete = _ => File.Delete(gone);

        var r = FolderOps.Transfer(src, Dir("USB"), TransferMode.Move, null);

        Assert.True(r.Ok);
        Assert.Equal("", r.Error);
        Assert.False(Directory.Exists(src));
    }

    [Fact]
    public void CrossDriveFileMove_SourceLeft_Warns()
    {
        var f = Touch("파일.txt");
        FolderOps.FileMove = (s, d) => File.Copy(s, d); // 복사는 됐지만 원본을 못 지운 경우

        var r = FolderOps.Transfer(f, Dir("USB"), TransferMode.Move, null);

        Assert.True(r.Ok);
        Assert.Equal(FolderOps.WarnSourceLeft, r.Error);
    }

    // ───────── 이름을 바꿀 때 폴더 ─────────
    static Config WithStorage(string storage, params Group[] groups)
    {
        var c = new Config { StoragePath = storage };
        c.Groups.AddRange(groups);
        return c;
    }

    [Fact]
    public void RenamePolicy_FolderMadeByGroupByInStorage_Automatic()
    {
        var g = new Group { Kind = "folder", FolderPath = @"C:\저장소\그룹", OwnedFolder = @"C:\저장소\그룹" };
        Assert.Equal(FolderRename.Automatic, Storage.RenamePolicy(WithStorage(@"C:\저장소", g), g, isProtected: false));
    }

    [Theory]
    [InlineData(@"C:\", @"C:\Users\나\Projects\web")] // 드라이브 전체가 저장소여도 연결만 한 폴더는 묻는다
    [InlineData(@"C:\", @"C:\Projects")]
    [InlineData(@"C:\저장소", @"D:\다른 곳")]
    public void RenamePolicy_LinkedFolder_Asks(string storage, string folder)
    {
        var g = new Group { Kind = "folder", FolderPath = folder };
        Assert.Equal(FolderRename.Ask, Storage.RenamePolicy(WithStorage(storage, g), g, isProtected: false));
    }

    [Fact]
    public void RenamePolicy_MadeButOutsideStorageNow_Asks()
    {
        var g = new Group { Kind = "folder", FolderPath = @"C:\옛 저장소\그룹", OwnedFolder = @"C:\옛 저장소\그룹" };
        Assert.Equal(FolderRename.Ask, Storage.RenamePolicy(WithStorage(@"D:\저장소", g), g, isProtected: false));
    }

    [Fact]
    public void RenamePolicy_ReconnectedToAnotherFolder_Asks()
    {
        var g = new Group { Kind = "folder", FolderPath = @"C:\저장소\연결한 폴더", OwnedFolder = @"C:\저장소\그룹" };
        Assert.Equal(FolderRename.Ask, Storage.RenamePolicy(WithStorage(@"C:\저장소", g), g, isProtected: false));
    }

    [Fact]
    public void RenamePolicy_ProtectedOrHoldingOthers_Keeps()
    {
        var g = new Group { Kind = "folder", FolderPath = @"C:\저장소\그룹", OwnedFolder = @"C:\저장소\그룹" };
        var inner = new Group { Kind = "folder", FolderPath = @"C:\저장소\그룹\안쪽" };
        Assert.Equal(FolderRename.Keep, Storage.RenamePolicy(WithStorage(@"C:\저장소", g), g, isProtected: true));
        Assert.Equal(FolderRename.Keep, Storage.RenamePolicy(WithStorage(@"C:\저장소", g, inner), g, isProtected: false));
    }

    [Fact]
    public void Convert_MarksFolderAsMade()
    {
        var g = new Group();
        Storage.Apply(g, new ConvertResult(@"C:\저장소\그룹", new List<UndoEntry>(), new List<string>()));
        Assert.Equal(@"C:\저장소\그룹", g.OwnedFolder);
    }

    [Fact]
    public void Config_OldFileWithoutOwnedFolder_Loads()
    {
        var g = System.Text.Json.JsonSerializer.Deserialize<Group>("{\"Name\":\"옛 그룹\",\"Kind\":\"folder\",\"FolderPath\":\"C:\\\\a\"}");
        Assert.Null(g!.OwnedFolder);
    }

    // ───────── 오류 문구 ─────────
    [Fact]
    public void RenameFolder_AccessDeniedAsIOException_KoreanMessage()
    {
        var d = Dir("그룹");
        FolderOps.DirectoryMove = (_, _) => throw new IOException("Access to the path is denied.", unchecked((int)0x80070005));

        var r = FolderOps.RenameFolder(d, "새 이름");

        Assert.False(r.Ok);
        Assert.Equal(FolderOps.ErrInUseOrDenied, r.Error);
    }

    // ───────── 검색 ─────────
    [Fact]
    public void Search_NameWithBrokenUnicode_DoesNotThrow()
    {
        Assert.False(FileSearch.Matches("이상한\uD800이름.txt", "보고서"));
        Assert.True(FileSearch.Matches("이상한\uD800보고서.txt", "보고서"));
    }

    // ───────── 되돌리기 기록은 여러 스레드에서 쓴다 ─────────
    [Fact]
    public void UndoLog_ConcurrentAddAndRename_NoLostOrThrow()
    {
        var log = new UndoLog(Path.Combine(_root, "undo.json"));
        var adds = Task.Run(() => { for (int i = 0; i < 150; i++) log.Add(new UndoEntry(@"C:\a\" + i, @"C:\그룹\" + i, DateTime.Now)); });
        var renames = Task.Run(() => { for (int i = 0; i < 400; i++) { log.RenameFolder(@"C:\그룹", @"C:\그룹"); _ = log.Entries.Count; } });

        Task.WaitAll(adds, renames);

        Assert.Equal(150, log.Entries.Select(e => e.To).Distinct().Count()); // 겹쳐 쓰면 같은 기록이 생기고 다른 기록은 사라진다
    }
}
