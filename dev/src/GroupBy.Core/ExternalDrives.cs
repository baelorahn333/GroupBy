namespace GroupBy;

/// <summary>연결된 외장 저장소. Id는 드라이브 문자가 바뀌어도 그대로인 Windows의 볼륨 번호다.</summary>
public record ExternalDrive(string Id, string Root, string Label);

/// <summary>어떤 드라이브를 외장 저장소로 볼지, "항상 그룹에 추가"를 켠 저장소를 칸으로 만들지 정한다.</summary>
public static class ExternalDrives
{
    const int Bus1394 = 4, BusUsb = 7, BusSd = 12, BusMmc = 13;

    /// <summary>이동식이거나, 고정 디스크로 보고해도 USB 등으로 연결되었으면 외장이다. busType을 모르면 null.</summary>
    public static bool IsExternal(DriveType type, int? busType) => type switch
    {
        DriveType.Removable => true,
        DriveType.Fixed => busType is Bus1394 or BusUsb or BusSd or BusMmc,
        _ => false,
    };

    /// <summary>외장 저장소에 있는 경로인가. 이런 곳의 파일은 휴지통에 들어가지 않을 수 있다.</summary>
    public static bool IsOnExternal(string path, IEnumerable<ExternalDrive> connected) =>
        connected.Any(d => Storage.IsSameOrInside(path, d.Root));

    /// <summary>외장 저장소를 오가는 프로그램·바로 가기는 바로 가기만 만들지 않는다. 기기를 빼면 링크가 끊긴다.</summary>
    public static DropAction ActionWhenExternal(DropAction action) =>
        action is DropAction.Shortcut or DropAction.CopyAsIs ? DropAction.Transfer : action;

    public static string Title(ExternalDrive d)
    {
        var letter = d.Root.TrimEnd('\\');
        return string.IsNullOrWhiteSpace(d.Label) ? $"{letter.TrimEnd(':')} 드라이브" : $"{d.Label} ({letter})";
    }

    public static bool IsPinned(Config cfg, ExternalDrive d) => cfg.PinnedDrives.Contains(d.Id, StringComparer.OrdinalIgnoreCase);

    public static void SetPinned(Config cfg, ExternalDrive d, bool pinned)
    {
        cfg.PinnedDrives.RemoveAll(id => string.Equals(id, d.Id, StringComparison.OrdinalIgnoreCase));
        if (pinned) cfg.PinnedDrives.Add(d.Id);
    }

    /// <summary>화면에만 쓰는 임시 그룹. 설정의 그룹 목록에 넣지 않는다.</summary>
    public static Group GroupFor(ExternalDrive d) =>
        new() { Id = "drive:" + d.Id, Name = Title(d), Kind = "folder", FolderPath = d.Root, DriveId = d.Id };

    /// <summary>지금 연결되어 있고 "항상 그룹에 추가"를 켠 저장소의 칸.</summary>
    public static List<Group> GroupsFor(Config cfg, IEnumerable<ExternalDrive> connected) =>
        connected.Where(d => IsPinned(cfg, d)).Select(GroupFor).ToList();
}
