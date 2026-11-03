namespace GroupBy.Tests;

[Collection("FolderOps")]
public class ReviewFixTests : IDisposable
{
    readonly TempDir _t = new();
    readonly string Src, Dst;
    static IOException NotSameDevice() => new("다른 드라이브", unchecked((int)0x80070011));

    public ReviewFixTests() { Src = _t.Sub("src"); Dst = _t.Sub("dst"); }

    public void Dispose()
    {
        FolderOps.DirectoryMove = Directory.Move;
        FolderOps.DirectoryDelete = FolderOps.DeleteTree;
        foreach (var f in Directory.GetFiles(_t.Path, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        _t.Dispose();
    }

    string Folder(params string[] files)
    {
        var d = Directory.CreateDirectory(Path.Combine(Src, "영상")).FullName;
        foreach (var f in files) TempDir.Touch(d, f);
        return d;
    }

    [Fact] // C1: 다른 드라이브 오류가 아니면 복사로 넘어가지 않는다
    public void Move_OtherIOError_NoFallback_SourceUntouched()
    {
        FolderOps.DirectoryMove = (_, _) => throw new IOException("다른 이유");
        var d = Folder("a.mp4");
        var r = FolderOps.Transfer(d, Dst, TransferMode.Move, null);
        Assert.False(r.Ok);
        Assert.True(File.Exists(Path.Combine(d, "a.mp4")));
        Assert.Empty(Directory.GetFileSystemEntries(Dst));
    }

    [Fact] // C1: 읽기 전용 파일이 있어도 끝까지 옮긴다
    public void Move_AcrossVolumes_ReadOnlyFile_Completes()
    {
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();
        var d = Folder("a.mp4", "ro.txt");
        File.SetAttributes(Path.Combine(d, "ro.txt"), FileAttributes.ReadOnly);
        var r = FolderOps.Transfer(d, Dst, TransferMode.Move, null);
        Assert.True(r.Ok);
        Assert.False(Directory.Exists(d));
        Assert.True(File.Exists(Path.Combine(Dst, "영상", "ro.txt")));
    }

    [Fact] // C1: 복사 후 원본 삭제가 실패하면 사실대로 알리고 되돌릴 수 있어야 한다
    public void Move_AcrossVolumes_SourceDeleteFails_ReportsPartialAndLogsUndo()
    {
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();
        FolderOps.DirectoryDelete = _ => throw new IOException("삭제 실패");
        var d = Folder("a.mp4");
        var log = new UndoLog(Path.Combine(_t.Path, "undo.json"));
        var r = FolderOps.Transfer(d, Dst, TransferMode.Move, log);
        Assert.True(r.Ok);
        Assert.Equal(FolderOps.WarnSourceLeft, r.Error);
        Assert.True(File.Exists(Path.Combine(Dst, "영상", "a.mp4")));
        Assert.Single(log.Entries);
    }

    [Fact] // C1: 복사 도중 실패하면 찌꺼기를 남기지 않는다 (읽기 전용 포함)
    public void Copy_FailsMidway_RemovesPartialCopy()
    {
        var d = Folder("ro.txt", "z.txt");
        File.SetAttributes(Path.Combine(d, "ro.txt"), FileAttributes.ReadOnly);
        using (new FileStream(Path.Combine(d, "z.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = FolderOps.Transfer(d, Dst, TransferMode.Copy, null);
            Assert.False(r.Ok);
        }
        Assert.Empty(Directory.GetFileSystemEntries(Dst));
        Assert.True(File.Exists(Path.Combine(d, "ro.txt")));
    }

    [Fact] // I2: 기록에 없는 항목도 되돌릴 수 있다 (30개를 넘는 일괄 이동)
    public void Undo_EntryNotInLog_StillWorks()
    {
        var f = TempDir.Touch(Src, "m.mp4");
        var r = FolderOps.Transfer(f, Dst, TransferMode.Move, null);
        var log = new UndoLog(Path.Combine(_t.Path, "undo.json"));
        Assert.True(log.Undo(new UndoEntry(f, r.Dest, DateTime.Now)).Ok);
        Assert.True(File.Exists(f));
    }

    [Fact] // I6: 열려 있기만 한 파일은 복사할 수 있다
    public void Copy_FileOpenForReading_Succeeds()
    {
        var f = TempDir.Touch(Src, "m.mp4");
        using var open = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.True(FolderOps.Transfer(f, Dst, TransferMode.Copy, null).Ok);
    }

    [Fact] // I5: 항목의 빈 값이 패널을 망가뜨리지 않는다
    public void Load_NullItemFields_Normalized()
    {
        var p = new Paths(_t.Path); p.EnsureDirs();
        File.WriteAllText(p.ConfigFile, """{"Groups":[{"Name":"a","Items":[{"Target":null,"Kind":null},{"Target":"C:/x.txt","Kind":null,"Name":null,"IconPath":null}]}]}""");
        var it = Assert.Single(Store.Load(p).Groups[0].Items);
        Assert.Equal("x.txt", it.Name);
        Assert.Equal("file", it.Kind);
        Assert.Equal("", it.IconPath);
    }

    [Fact] // I8: 깨진 설정을 알 수 있고, 이전 백업을 덮어쓰지 않는다
    public void Load_Broken_ReportsAndKeepsEarlierBackup()
    {
        var p = new Paths(_t.Path); p.EnsureDirs();
        File.WriteAllText(p.ConfigFile, "{ one");
        Store.Load(p, out bool broken);
        Assert.True(broken);
        File.WriteAllText(p.ConfigFile, "{ two");
        Store.Load(p, out _);
        Assert.Equal("{ one", File.ReadAllText(p.ConfigFile + ".broken"));
        Assert.Equal(2, Directory.GetFiles(_t.Path, "config.json.broken*").Length);
    }

    [Fact]
    public void Load_Good_NotBroken()
    {
        var p = new Paths(_t.Path); p.EnsureDirs();
        Store.Save(new Config(), p);
        Store.Load(p, out bool broken);
        Assert.False(broken);
    }

    [Fact] // I9: 읽기 전용 파일이 있어도 zip 내보내기가 성공으로 끝난다
    public void ToZip_ReadOnlySource_DoesNotThrow()
    {
        var f = TempDir.Touch(Src, "ro.txt");
        File.SetAttributes(f, FileAttributes.ReadOnly);
        var g = new Group { Name = "g", Items = { new Item { Name = "ro", Target = f, Kind = "file" } } };
        var r = Exporter.ToZip(g, Path.Combine(Dst, "g.zip"));
        Assert.True(File.Exists(r.Output));
        Assert.Empty(r.Failed);
    }
}
