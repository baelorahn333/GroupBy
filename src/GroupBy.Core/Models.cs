namespace GroupBy;

/// <summary>그룹 안의 항목. 원본 파일이 아니라 "바로가기 정보"만 저장한다.</summary>
public class Item
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    /// <summary>app | file | folder | url</summary>
    public string Kind { get; set; } = "app";
    public string IconPath { get; set; } = "";
    /// <summary>폴더 그룹의 .url 파일처럼, 항목 뒤에 실제 파일이 있을 때 그 파일 (저장하지 않는다)</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SourceFile { get; set; }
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
    /// <summary>GroupBy가 만들어 준 폴더의 경로. 연결만 한 폴더는 없다. 이름을 바꿀 때 묻지 않아도 되는지 판단한다.</summary>
    public string? OwnedFolder { get; set; }
    /// <summary>이 그룹만의 칸 안 아이콘 배열. 없으면 전체 설정을 따른다.</summary>
    public GridSize? PreviewGrid { get; set; }
    /// <summary>그룹 칸에 대신 보여 줄 사진 (covers 폴더의 사본)</summary>
    public string? CoverImage { get; set; }

    /// <summary>끌어서 정한 아이콘 순서 (파일 이름). 없으면 이름순이다.</summary>
    public List<string>? ItemOrder { get; set; }

    /// <summary>외장 저장소의 임시 칸이면 그 볼륨 번호 (저장하지 않는다)</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? DriveId { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsDrive => DriveId != null;

    public bool IsFolder => Kind == "folder";
}

public class Config
{
    public int Version { get; set; } = 1;
    /// <summary>"taskbar"면 윈도우 작업표시줄 색을 따른다. 그 밖에는 skins 폴더의 스킨 이름.</summary>
    public string Skin { get; set; } = Skins.TaskbarId;
    /// <summary>그룹 목록 배열</summary>
    public GridSize GroupGrid { get; set; } = new(3, 3);
    /// <summary>그룹 안 아이콘 배열</summary>
    public GridSize ItemGrid { get; set; } = new(4, 4);
    /// <summary>그룹 칸 안에 보이는 미리보기 아이콘 배열</summary>
    public GridSize PreviewGrid { get; set; } = new(2, 2);
    /// <summary>그룹 폴더를 만드는 저장소. 비어 있으면 처음 그룹을 만들 때 묻는다.</summary>
    public string StoragePath { get; set; } = "";
    public List<Group> Groups { get; set; } = new();
    /// <summary>"항상 그룹에 추가"를 켠 외장 저장소의 볼륨 번호</summary>
    public List<string> PinnedDrives { get; set; } = new();

    /// <summary>그룹 배열이 가로 한 줄일 때 한 줄에 보일 최대 그룹 수. 0이면 화면에 맞춘다.</summary>
    public int GroupSingleRowMax { get; set; }

    /// <summary>그룹 목록의 실제 열 수. 화면에 들어가지 않으면 화면이 우선이다.</summary>
    public int GroupColumnsFor(int groupCount, int screenColumns) =>
        GroupGrid.ColumnsFor(groupCount, GroupGrid.IsSingleRow && GroupSingleRowMax > 0 ? Math.Min(screenColumns, GroupSingleRowMax) : screenColumns);

    /// <summary>그룹을 열었을 때 배열이 가로 한 줄이면 한 줄에 보일 최대 아이콘 수. 0이면 화면에 맞춘다.</summary>
    public int ItemSingleRowMax { get; set; }

    /// <summary>그룹을 열었을 때 실제 열 수. 화면에 들어가지 않으면 화면이 우선이다.</summary>
    public int ItemColumnsFor(int itemCount, int screenColumns) =>
        ItemGrid.ColumnsFor(itemCount, ItemGrid.IsSingleRow && ItemSingleRowMax > 0 ? Math.Min(screenColumns, ItemSingleRowMax) : screenColumns);

    /// <summary>이 그룹의 칸 안 아이콘 배열</summary>
    public GridSize PreviewOf(Group g) => g.PreviewGrid ?? PreviewGrid;
}
