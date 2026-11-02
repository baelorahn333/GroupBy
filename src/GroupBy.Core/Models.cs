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
    /// <summary>"taskbar"면 윈도우 작업표시줄 색을 따른다. 그 밖에는 skins 폴더의 스킨 이름.</summary>
    public string Skin { get; set; } = Skins.TaskbarId;
    /// <summary>패널 창 폭</summary>
    public double PanelWidth { get; set; } = 300;
    /// <summary>그룹과 창 가장자리 사이 여백</summary>
    public double PanelPadding { get; set; } = 15;
    public bool Autostart { get; set; } = true;
    public bool ImsImportDone { get; set; }
    public List<Group> Groups { get; set; } = new();
}
