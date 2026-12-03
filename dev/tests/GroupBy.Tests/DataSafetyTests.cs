using Xunit;

namespace GroupBy.Tests;

/// <summary>실사용 전 데이터 안전 점검에서 나온 문제들.</summary>
[Collection("FolderOps")]
public class DataSafetyTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "GroupByTest_" + Guid.NewGuid().ToString("N"));
    readonly Paths _p;

    public DataSafetyTests()
    {
        Directory.CreateDirectory(_root);
        _p = new Paths(Path.Combine(_root, "설정"));
        Directory.CreateDirectory(_p.Root);
    }

    public void Dispose()
    {
        FolderOps.DirectoryMove = Directory.Move;
        FolderOps.BeforeSourceDelete = _ => { };
        FolderOps.FileMove = File.Move;
        FolderOps.AfterFileCopy = _ => { };
        FolderOps.OtherVolume = FolderOps.DifferentRoots;
        Directory.Delete(_root, true);
    }

    static Config OneGroup(string name = "소중한 그룹")
    {
        var c = new Config();
        c.Groups.Add(new Group { Name = name, Kind = "folder", FolderPath = @"C:\a" });
        return c;
    }

    static IOException NotSameDevice() => new("다른 드라이브", unchecked((int)0x80070011));

    string Touch(string relative, string text = "원본 내용")
    {
        var p = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
        return p;
    }

    // ───────── 그룹 목록 보호 ─────────
    [Fact]
    public void Locked_ThenSave_KeepsOriginalAsBackup()
    {
        Store.Save(OneGroup(), _p);
        Config loaded;
        using (new FileStream(_p.ConfigFile, FileMode.Open, FileAccess.Read, FileShare.None))
            loaded = Store.Load(_p, out _);

        Store.Save(loaded, _p);

        var kept = Directory.GetFiles(_p.Root, "config.json.broken*").Select(File.ReadAllText);
        Assert.Contains(kept, t => t.Contains("소중한 그룹"));
    }

    [Fact]
    public void BrieflyLocked_LoadsNormally()
    {
        Store.Save(OneGroup(), _p);
        var hold = new FileStream(_p.ConfigFile, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Run(async () => { await Task.Delay(150); hold.Dispose(); });

        var loaded = Store.Load(_p, out bool broken);
        release.Wait();

        Assert.False(broken);
        Assert.Single(loaded.Groups);
    }

    [Fact]
    public void Save_KeepsPreviousVersion()
    {
        Store.Save(OneGroup("첫 번째"), _p);
        Store.Save(OneGroup("두 번째"), _p);

        Assert.Contains("첫 번째", File.ReadAllText(_p.ConfigFile + ".bak"));
        Assert.Contains("두 번째", File.ReadAllText(_p.ConfigFile));
    }

    [Fact]
    public void EmptyConfig_RecoversFromPreviousVersion()
    {
        Store.Save(OneGroup("첫 번째"), _p);
        Store.Save(OneGroup("두 번째"), _p);
        File.WriteAllText(_p.ConfigFile, ""); // 전원이 꺼져 내용이 빈 경우

        var loaded = Store.Load(_p, out bool broken);

        Assert.True(broken);
        Assert.Equal("첫 번째", Assert.Single(loaded.Groups).Name);
    }

    [Fact]
    public void BrokenConfig_NeverReplacesGoodBackup()
    {
        Store.Save(OneGroup("첫 번째"), _p);
        Store.Save(OneGroup("두 번째"), _p);
        File.WriteAllText(_p.ConfigFile, "{ 깨진 내용");

        var loaded = Store.Load(_p, out _);
        Store.Save(loaded, _p);

        Assert.Contains("첫 번째", File.ReadAllText(_p.ConfigFile + ".bak"));
    }

    // ───────── 복사본 확인 ─────────
    [Fact]
    public void CrossDriveFolderMove_BadCopy_KeepsSourceAndRemovesCopy()
    {
        var src = Directory.CreateDirectory(Path.Combine(_root, "옮길 폴더")).FullName;
        var f = Touch(@"옮길 폴더\보고서.txt");
        var usb = Directory.CreateDirectory(Path.Combine(_root, "USB")).FullName;
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();
        FolderOps.AfterFileCopy = d => File.WriteAllText(d, "망가진 내용");

        var r = FolderOps.Transfer(src, usb, TransferMode.Move, null);

        Assert.False(r.Ok);
        Assert.Equal(FolderOps.ErrCopyMismatch, r.Error);
        Assert.Equal("원본 내용", File.ReadAllText(f));
        Assert.Empty(Directory.GetFileSystemEntries(usb));
    }

    [Fact]
    public void CrossDriveFolderMove_SameLengthDifferentContent_Refused()
    {
        var src = Directory.CreateDirectory(Path.Combine(_root, "옮길 폴더")).FullName;
        var f = Touch(@"옮길 폴더\보고서.txt", "AAAA");
        var usb = Directory.CreateDirectory(Path.Combine(_root, "USB")).FullName;
        FolderOps.DirectoryMove = (_, _) => throw NotSameDevice();
        FolderOps.AfterFileCopy = d => File.WriteAllText(d, "BBBB");

        var r = FolderOps.Transfer(src, usb, TransferMode.Move, null);

        Assert.Equal(FolderOps.ErrCopyMismatch, r.Error);
        Assert.Equal("AAAA", File.ReadAllText(f));
    }

    [Fact]
    public void CrossDriveFileMove_BadCopy_KeepsSourceAndRemovesCopy()
    {
        var f = Touch("보고서.txt");
        var usb = Directory.CreateDirectory(Path.Combine(_root, "USB")).FullName;
        FolderOps.OtherVolume = (_, _) => true;
        FolderOps.AfterFileCopy = d => File.WriteAllText(d, "망가진 내용");

        var r = FolderOps.Transfer(f, usb, TransferMode.Move, null);

        Assert.False(r.Ok);
        Assert.Equal(FolderOps.ErrCopyMismatch, r.Error);
        Assert.Equal("원본 내용", File.ReadAllText(f));
        Assert.Empty(Directory.GetFileSystemEntries(usb));
    }

    [Fact]
    public void CrossDriveFileMove_GoodCopy_MovesReadOnlyFile()
    {
        var f = Touch("보고서.txt");
        File.SetAttributes(f, FileAttributes.ReadOnly);
        var usb = Directory.CreateDirectory(Path.Combine(_root, "USB")).FullName;
        FolderOps.OtherVolume = (_, _) => true;

        var r = FolderOps.Transfer(f, usb, TransferMode.Move, null);

        Assert.True(r.Ok, r.Error);
        Assert.Equal("", r.Error);
        Assert.False(File.Exists(f));
        Assert.Equal("원본 내용", File.ReadAllText(r.Dest));
        File.SetAttributes(r.Dest, FileAttributes.Normal);
    }

    [Fact]
    public void CrossDriveFileMove_EditedAfterCopy_KeepsSourceAndWarns()
    {
        var f = Touch("보고서.txt");
        var usb = Directory.CreateDirectory(Path.Combine(_root, "USB")).FullName;
        FolderOps.OtherVolume = (_, _) => true;
        FolderOps.BeforeSourceDelete = _ => File.WriteAllText(f, "복사 뒤에 고친 내용");

        var r = FolderOps.Transfer(f, usb, TransferMode.Move, null);

        Assert.True(r.Ok);
        Assert.StartsWith(FolderOps.WarnSourceChanged, r.Error);
        Assert.Equal("복사 뒤에 고친 내용", File.ReadAllText(f));
    }

    [Fact]
    public void CopyMode_DoesNotVerifyOrTouchSource()
    {
        var src = Directory.CreateDirectory(Path.Combine(_root, "옮길 폴더")).FullName;
        Touch(@"옮길 폴더\보고서.txt");
        var calls = 0;
        FolderOps.AfterFileCopy = _ => calls++;

        var r = FolderOps.Transfer(src, Path.Combine(_root, "USB"), TransferMode.Copy, null);

        Assert.True(r.Ok, r.Error);
        Assert.Equal(0, calls);
    }
}
