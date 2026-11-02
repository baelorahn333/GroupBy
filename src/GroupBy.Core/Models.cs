namespace GroupBy;

/// <summary>그룹 안의 항목. 원본 파일이 아니라 "바로가기 정보"만 저장한다.</summary>
public class Item
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    /// <summary>app | file | folder | url</summary>
    public string Kind { get; set; } = "app";
    public string IconPath { get; set; } = "";
}

public class Group
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "새 그룹";
    /// <summary>list(위치만 기억) | folder(진짜 폴더와 연결)</summary>
    public string Kind { get; set; } = "list";
    public List<Item> Items { get; set; } = new();
    /// <summary>폴더 그룹일 때 연결된 폴더</summary>
    public string FolderPath { get; set; } = "";
    /// <summary>폴더 그룹에 파일을 놓을 때 묻지 않고 옮기기</summary>
    public bool MoveWithoutAsking { get; set; }

    public bool IsFolder => Kind == "folder";
}

public class Config
{
    public int Version { get; set; } = 1;
    public string Skin { get; set; } = "glass-sky";
    /// <summary>유리 색 농도 (0 = 완전히 맑음, 1 = 불투명)</summary>
    public double GlassAlpha { get; set; } = 0.35;
    /// <summary>뒤를 흐리게 할지 (윈도우 흐림은 세기를 조절할 수 없어 켜고 끄기만 된다)</summary>
    public bool GlassBlur { get; set; }
    public bool Autostart { get; set; } = true;
    public bool ImsImportDone { get; set; }
    public List<Group> Groups { get; set; } = new();
}
