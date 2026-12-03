using Xunit;

namespace GroupBy.Tests;

/// <summary>v0.3 이후 코드 검토에서 나온 문제들.</summary>
[Collection("FolderOps")]
public class ReviewV03Tests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "GroupByTest_" + Guid.NewGuid().ToString("N"));

    public ReviewV03Tests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        FolderOps.AfterFileCopy = _ => { };
        FolderOps.OtherVolume = FolderOps.DifferentRoots;
        FolderOps.BeforeSourceDelete = _ => { };
        Directory.Delete(_root, true);
    }

    // ───────── 드라이브 바로 아래에 다시 놓기 ─────────
    [Theory]
    [InlineData(@"D:\폴더")]
    [InlineData(@"D:\setup.exe")]
    [InlineData(@"D:\a.lnk")]
    [InlineData(@"D:\a.url")]
    [InlineData(@"D:\보고서.txt")]
    public void Classify_AlreadyInDriveRoot_Skips(string path) =>
        Assert.Equal(DropAction.Skip, FolderOps.Classify(path, @"D:\"));

    // ───────── 외장 저장소와 프로그램 ─────────
    static readonly ExternalDrive[] Usb = { new("번호", @"D:\", "") };

    [Theory]
    [InlineData(DropAction.Shortcut, DropAction.Transfer)]
    [InlineData(DropAction.CopyAsIs, DropAction.Transfer)]
    [InlineData(DropAction.Transfer, DropAction.Transfer)]
    [InlineData(DropAction.Skip, DropAction.Skip)]
    public void ExternalDrop_NeverLeavesOnlyAShortcut(DropAction before, DropAction after) =>
        Assert.Equal(after, ExternalDrives.ActionWhenExternal(before));

    [Theory]
    [InlineData(@"D:\a\b.txt", true)]
    [InlineData(@"d:\", true)]
    [InlineData(@"C:\a\b.txt", false)]
    [InlineData(@"DD:\a", false)]
    public void IsOnExternal_ByRoot(string path, bool expected) =>
        Assert.Equal(expected, ExternalDrives.IsOnExternal(path, Usb));

    // ───────── 설정 파일이 사라진 경우 ─────────
    [Fact]
    public void MissingConfig_RecoversFromPreviousVersion()
    {
        var p = new Paths(_root);
        var c = new Config();
        c.Groups.Add(new Group { Name = "첫 번째", Kind = "folder", FolderPath = @"C:\a" });
        Store.Save(c, p);
        Store.Save(c, p);
        File.Delete(p.ConfigFile);

        var loaded = Store.Load(p, out bool broken);

        Assert.True(broken); // 커버 정리를 건너뛰고 사용자에게 알린다
        Assert.Equal("첫 번째", Assert.Single(loaded.Groups).Name);
    }

    [Fact]
    public void FirstRun_NoFiles_NotBroken()
    {
        var loaded = Store.Load(new Paths(_root), out bool broken);

        Assert.False(broken);
        Assert.Empty(loaded.Groups);
    }

    // ───────── 복사본 비교 (저장 장치에서 다시 읽기) ─────────
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4095)]
    [InlineData(4096)]
    [InlineData(4097)]
    [InlineData(1048576)]
    [InlineData(3000001)]
    public void CrossVolumeMove_AnySize_PassesVerification(int size)
    {
        var f = Path.Combine(_root, "파일.bin");
        var bytes = new byte[size];
        new Random(size).NextBytes(bytes);
        File.WriteAllBytes(f, bytes);
        FolderOps.OtherVolume = (_, _) => true;

        var r = FolderOps.Transfer(f, Path.Combine(_root, "USB"), TransferMode.Move, null);

        Assert.True(r.Ok, r.Error);
        Assert.Equal("", r.Error);
        Assert.False(File.Exists(f));
        Assert.Equal(bytes, File.ReadAllBytes(r.Dest));
    }

    [Theory]
    [InlineData(4097)]
    [InlineData(3000001)]
    public void CrossVolumeMove_LastByteDiffers_Refused(int size)
    {
        var f = Path.Combine(_root, "파일.bin");
        File.WriteAllBytes(f, new byte[size]);
        FolderOps.OtherVolume = (_, _) => true;
        FolderOps.AfterFileCopy = d =>
        {
            var b = File.ReadAllBytes(d);
            b[^1] = 1;
            File.WriteAllBytes(d, b);
        };

        var r = FolderOps.Transfer(f, Path.Combine(_root, "USB"), TransferMode.Move, null);

        Assert.Equal(FolderOps.ErrCopyMismatch, r.Error);
        Assert.True(File.Exists(f));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "USB")));
    }

    [Fact]
    public void CrossVolumeMove_DestReaderDeniesWrite_DoesNotFail()
    {
        var f = Path.Combine(_root, "파일.bin");
        File.WriteAllBytes(f, new byte[5000]);
        FolderOps.OtherVolume = (_, _) => true;
        FileStream? reader = null;
        FolderOps.AfterFileCopy = d => reader = new FileStream(d, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // 미리보기 프로그램 등

        var r = FolderOps.Transfer(f, Path.Combine(_root, "USB"), TransferMode.Move, null);
        reader?.Dispose();

        Assert.True(r.Ok, r.Error);
        Assert.Equal("", r.Error);
    }

    [Fact]
    public void CrossVolumeMove_SourceGoneBeforeDelete_NoWarning()
    {
        var f = Path.Combine(_root, "파일.bin");
        File.WriteAllBytes(f, new byte[10]);
        FolderOps.OtherVolume = (_, _) => true;
        FolderOps.BeforeSourceDelete = File.Delete;

        var r = FolderOps.Transfer(f, Path.Combine(_root, "USB"), TransferMode.Move, null);

        Assert.True(r.Ok);
        Assert.Equal("", r.Error);
    }
}
