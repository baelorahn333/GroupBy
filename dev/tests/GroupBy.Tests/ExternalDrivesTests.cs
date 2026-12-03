using System.Text.Json;
using Xunit;

namespace GroupBy.Tests;

/// <summary>외장 저장소: 어떤 드라이브를 보여 줄지, "항상 그룹에 추가" 기억.</summary>
public class ExternalDrivesTests
{
    const int Sata = 11, Nvme = 17, Usb = 7, Sd = 12;

    static readonly ExternalDrive D = new(@"\\?\Volume{1111}\", @"D:\", "");
    static readonly ExternalDrive E = new(@"\\?\Volume{2222}\", @"E:\", "자료");

    [Theory]
    [InlineData(DriveType.Removable, null, true)]
    [InlineData(DriveType.Removable, Usb, true)]
    [InlineData(DriveType.Fixed, Usb, true)] // 외장 하드는 고정 디스크로 보고하기도 한다
    [InlineData(DriveType.Fixed, Sd, true)]
    [InlineData(DriveType.Fixed, Sata, false)] // PC 안의 두 번째 디스크
    [InlineData(DriveType.Fixed, Nvme, false)]
    [InlineData(DriveType.Fixed, null, false)]
    [InlineData(DriveType.Network, Usb, false)]
    [InlineData(DriveType.CDRom, Usb, false)]
    public void IsExternal_ByTypeAndBus(DriveType type, int? bus, bool expected) =>
        Assert.Equal(expected, ExternalDrives.IsExternal(type, bus));

    [Fact]
    public void Title_UsesLabelOrDefault()
    {
        Assert.Equal("D 드라이브", ExternalDrives.Title(D));
        Assert.Equal("자료 (E:)", ExternalDrives.Title(E));
    }

    [Fact]
    public void Pin_IsRememberedByIdNotLetter()
    {
        var cfg = new Config();
        ExternalDrives.SetPinned(cfg, D, true);

        var sameDeviceNewLetter = D with { Root = @"F:\" };
        var otherDeviceSameLetter = new ExternalDrive(@"\\?\Volume{3333}\", @"D:\", "");

        Assert.True(ExternalDrives.IsPinned(cfg, sameDeviceNewLetter));
        Assert.False(ExternalDrives.IsPinned(cfg, otherDeviceSameLetter));
    }

    [Fact]
    public void Pin_TwiceThenUnpin_LeavesNothing()
    {
        var cfg = new Config();
        ExternalDrives.SetPinned(cfg, D, true);
        ExternalDrives.SetPinned(cfg, D, true);
        Assert.Single(cfg.PinnedDrives);

        ExternalDrives.SetPinned(cfg, D, false);

        Assert.Empty(cfg.PinnedDrives);
    }

    [Fact]
    public void GroupsFor_OnlyPinnedAndConnected()
    {
        var cfg = new Config();
        ExternalDrives.SetPinned(cfg, E, true);
        ExternalDrives.SetPinned(cfg, new ExternalDrive("뽑혀 있는 기기", @"G:\", ""), true);

        var g = Assert.Single(ExternalDrives.GroupsFor(cfg, new[] { D, E }));

        Assert.Equal(@"E:\", g.FolderPath);
        Assert.Equal("자료 (E:)", g.Name);
        Assert.True(g.IsFolder);
        Assert.True(g.IsDrive);
        Assert.Empty(cfg.Groups); // 칸은 설정의 그룹 목록에 들어가지 않는다
    }

    [Fact]
    public void DriveGroup_IsNeverWrittenAsDrive()
    {
        var g = ExternalDrives.GroupFor(D);

        var json = JsonSerializer.Serialize(g);

        Assert.DoesNotContain("DriveId", json);
        Assert.DoesNotContain("IsDrive", json);
    }

    [Fact]
    public void DriveRoot_IsProtected_SoGroupOutOnlyCopies()
    {
        Assert.True(FolderOps.IsProtectedFolder(D.Root, Array.Empty<string>()));
        Assert.Equal(GroupOutChoice.CopyOnly, GroupOut.ChoiceFor(D.Root, @"C:\다른 곳", isProtected: true));
    }

    [Fact]
    public void OldConfig_WithoutPinnedDrives_Loads()
    {
        var dir = Path.Combine(Path.GetTempPath(), "GroupByTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var p = new Paths(dir);
            File.WriteAllText(p.ConfigFile, "{\"PinnedDrives\":null,\"Groups\":[]}");
            Assert.Empty(Store.Load(p).PinnedDrives);
        }
        finally { Directory.Delete(dir, true); }
    }
}
