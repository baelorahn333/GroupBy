namespace GroupBy;

/// <summary>Group by가 쓰는 파일 위치. 모두 한 폴더(기본 %AppData%\GroupBy) 안에만 둔다.</summary>
public class Paths
{
    public string Root { get; }
    public string ConfigFile => Path.Combine(Root, "config.json");
    public string UndoFile => Path.Combine(Root, "undo.json");
    public string SkinsDir => Path.Combine(Root, "skins");
    public string IconsDir => Path.Combine(Root, "icons");
    public string LinksDir => Path.Combine(Root, "links");
    public string CoversDir => Path.Combine(Root, "covers");
    public string LogFile => Path.Combine(Root, "log.txt");
    public string FlagFile => Path.Combine(Root, "running.flag");

    public Paths(string root) => Root = root;

    public static Paths Default { get; } =
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GroupBy"));

    public void EnsureDirs()
    {
        foreach (var d in new[] { Root, SkinsDir, IconsDir, LinksDir, CoversDir })
            Directory.CreateDirectory(d);
    }
}
