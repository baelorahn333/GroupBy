namespace GroupBy.Tests;

[Collection("FolderOps")] // DirectoryMove를 바꾸는 테스트가 있어 순서대로 돌린다
public class FolderOpsTests : IDisposable
{
    readonly TempDir _t = new();
    readonly string Src, Dst, UndoFile;

    public FolderOpsTests()
    {
        Src = _t.Sub("src");
        Dst = _t.Sub("dst");
        UndoFile = Path.Combine(_t.Path, "undo.json");
    }

    public void Dispose()
    {
        FolderOps.DirectoryMove = Directory.Move;
        _t.Dispose();
    }

    static string Touch(string folder, string name, string content = "x") => TempDir.Touch(folder, name, content);

    [Fact]
    public void UniqueName_FreeName_Unchanged() => Assert.Equal("a.mp4", FolderOps.UniqueName(Dst, "a.mp4"));

    [Fact]
    public void UniqueName_SkipsExistingNumbers()
    {
        Touch(Dst, "a.mp4"); Touch(Dst, "a (2).mp4");
        Assert.Equal("a (3).mp4", FolderOps.UniqueName(Dst, "a.mp4"));
    }

    [Fact]
    public void UniqueName_FolderWithoutExtension()
    {
        Directory.CreateDirectory(Path.Combine(Dst, "영상"));
        Assert.Equal("영상 (2)", FolderOps.UniqueName(Dst, "영상"));
    }

    [Fact]
    public void Transfer_Move_MovesAndLogs()
    {
        var f = Touch(Src, "m.mp4");
        var log = new UndoLog(UndoFile);
        var r = FolderOps.Transfer(f, Dst, TransferMode.Move, log);
        Assert.True(r.Ok);
        Assert.False(File.Exists(f));
        Assert.True(File.Exists(Path.Combine(Dst, "m.mp4")));
        Assert.Single(log.Entries);
        Assert.Equal(f, log.Entries[0].From);
    }

    [Fact]
    public void Transfer_Copy_KeepsSourceAndDoesNotLog()
    {
        var f = Touch(Src, "m.mp4");
        var log = new UndoLog(UndoFile);
        Assert.True(FolderOps.Transfer(f, Dst, TransferMode.Copy, log).Ok);
        Assert.True(File.Exists(f));
        Assert.True(File.Exists(Path.Combine(Dst, "m.mp4")));
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Transfer_NameTaken_DoesNotOverwrite()
    {
        Touch(Dst, "m.mp4", "old");
        var f = Touch(Src, "m.mp4", "new");
        var r = FolderOps.Transfer(f, Dst, TransferMode.Move, null);
        Assert.True(r.Ok);
        Assert.EndsWith("m (2).mp4", r.Dest);
        Assert.Equal("old", File.ReadAllText(Path.Combine(Dst, "m.mp4")));
        Assert.Equal("new", File.ReadAllText(r.Dest));
    }

    [Fact]
    public void Transfer_LockedFile_FailsAndKeepsSource()
    {
        var f = Touch(Src, "m.mp4");
        using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = FolderOps.Transfer(f, Dst, TransferMode.Move, null);
            Assert.False(r.Ok);
            Assert.Equal("다른 프로그램에서 사용 중입니다.", r.Error);
        }
        Assert.True(File.Exists(f));
        Assert.Empty(Directory.GetFileSystemEntries(Dst));
    }

    [Fact]
    public void Transfer_MissingSource_Fails()
    {
        var r = FolderOps.Transfer(Path.Combine(Src, "none.mp4"), Dst, TransferMode.Move, null);
        Assert.False(r.Ok);
        Assert.Equal("원본을 찾을 수 없습니다.", r.Error);
    }

    [Fact]
    public void Transfer_IntoItself_Fails()
    {
        var d = _t.Sub(@"src\영상");
        var r = FolderOps.Transfer(Src, d, TransferMode.Move, null);
        Assert.False(r.Ok);
        Assert.True(Directory.Exists(Src));
    }

    [Fact]
    public void Transfer_DirectoryAcrossVolumes_FallsBackToCopyDelete()
    {
        FolderOps.DirectoryMove = (_, _) => throw new IOException("다른 드라이브", unchecked((int)0x80070011));
        var d = Directory.CreateDirectory(Path.Combine(Src, "영상")).FullName;
        Touch(d, "x.mp4");
        Touch(d, @"sub\y.mp4");
        var r = FolderOps.Transfer(d, Dst, TransferMode.Move, null);
        Assert.True(r.Ok);
        Assert.False(Directory.Exists(d));
        Assert.True(File.Exists(Path.Combine(Dst, "영상", "x.mp4")));
        Assert.True(File.Exists(Path.Combine(Dst, "영상", "sub", "y.mp4")));
    }

    [Fact]
    public void Transfer_DirectoryCopyFallback_LockedFile_LeavesNoPartialCopy()
    {
        FolderOps.DirectoryMove = (_, _) => throw new IOException("다른 드라이브", unchecked((int)0x80070011));
        var d = Directory.CreateDirectory(Path.Combine(Src, "영상")).FullName;
        Touch(d, "a.mp4");
        var locked = Touch(d, "b.mp4");
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = FolderOps.Transfer(d, Dst, TransferMode.Move, null);
            Assert.False(r.Ok);
        }
        Assert.True(File.Exists(Path.Combine(d, "a.mp4")));
        Assert.True(File.Exists(locked));
        Assert.Empty(Directory.GetFileSystemEntries(Dst));
    }

    [Fact]
    public void Undo_MovesBack()
    {
        var f = Touch(Src, "m.mp4");
        var log = new UndoLog(UndoFile);
        FolderOps.Transfer(f, Dst, TransferMode.Move, log);
        var r = log.Undo(log.Entries[0]);
        Assert.True(r.Ok);
        Assert.True(File.Exists(f));
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Undo_WhenOriginalNameTaken_UsesUniqueName()
    {
        var f = Touch(Src, "m.mp4");
        var log = new UndoLog(UndoFile);
        FolderOps.Transfer(f, Dst, TransferMode.Move, log);
        Touch(Src, "m.mp4", "someone else");
        var r = log.Undo(log.Entries[0]);
        Assert.True(r.Ok);
        Assert.EndsWith("m (2).mp4", r.Dest);
        Assert.Equal("someone else", File.ReadAllText(f));
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Undo_WhenOriginalFolderGone_RecreatesIt()
    {
        var sub = _t.Sub(@"src\내려받기");
        var f = Touch(sub, "m.mp4");
        var log = new UndoLog(UndoFile);
        FolderOps.Transfer(f, Dst, TransferMode.Move, log);
        Directory.Delete(sub);
        Assert.True(log.Undo(log.Entries[0]).Ok);
        Assert.True(File.Exists(f));
    }

    [Fact]
    public void UndoLog_KeepsLatestUpToMax_AndPersists()
    {
        var log = new UndoLog(UndoFile);
        for (int i = 0; i < UndoLog.Max + 5; i++) log.Add(new UndoEntry($"a{i}", $"b{i}", DateTime.Now));
        var again = new UndoLog(UndoFile);
        Assert.Equal(UndoLog.Max, again.Entries.Count);
        Assert.Equal($"a{UndoLog.Max + 4}", again.Entries[0].From);
    }

    [Fact]
    public void UndoLog_BrokenFile_StartsEmpty()
    {
        File.WriteAllText(UndoFile, "nope");
        Assert.Empty(new UndoLog(UndoFile).Entries);
    }

    [Fact]
    public void List_FoldersFirstAndSkipsHidden()
    {
        Touch(Dst, "b.txt"); Touch(Dst, "a.txt");
        Directory.CreateDirectory(Path.Combine(Dst, "z폴더"));
        var hidden = Touch(Dst, "h.txt");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        var names = FolderOps.List(Dst).Select(Path.GetFileName).ToArray();
        Assert.Equal(new[] { "z폴더", "a.txt", "b.txt" }, names);
    }

    [Fact]
    public void List_MissingFolder_Empty() => Assert.Empty(FolderOps.List(Path.Combine(Dst, "없음")));
}
