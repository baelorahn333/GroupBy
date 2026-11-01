using System.IO.Compression;

namespace GroupBy;

/// <summary>내보내기 결과. Failed는 (원본 위치, 이유) 목록.</summary>
public record ExportReport(string Output, List<(string Target, string Reason)> Failed);

/// <summary>목록 그룹을 폴더나 zip으로 내보낸다. 원본은 복사만 하고 건드리지 않는다.</summary>
public static class Exporter
{
    public const string ErrApp = "프로그램은 내보내지 않아요";

    public static ExportReport ToFolder(Group g, string parentDir)
    {
        Directory.CreateDirectory(parentDir);
        var output = Path.Combine(parentDir, FolderOps.UniqueName(parentDir, SafeName(g.Name)));
        Directory.CreateDirectory(output);
        return new ExportReport(output, Fill(g, output));
    }

    public static ExportReport ToZip(Group g, string zipPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(zipPath))!;
        Directory.CreateDirectory(dir);
        var output = Path.Combine(dir, FolderOps.UniqueName(dir, Path.GetFileName(zipPath)));
        var temp = Path.Combine(Path.GetTempPath(), "GroupByExport", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            var failed = Fill(g, temp);
            ZipFile.CreateFromDirectory(temp, output, CompressionLevel.Optimal, includeBaseDirectory: false);
            return new ExportReport(output, failed);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch (IOException) { }
        }
    }

    static List<(string, string)> Fill(Group g, string output)
    {
        var failed = new List<(string, string)>();
        foreach (var it in g.Items)
        {
            switch (it.Kind)
            {
                case "url":
                    var name = FolderOps.UniqueName(output, SafeName(it.Name) + ".url");
                    File.WriteAllText(Path.Combine(output, name), $"[InternetShortcut]\r\nURL={it.Target}\r\n");
                    break;
                case "app" when !it.Target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase):
                    failed.Add((it.Target, ErrApp));
                    break;
                default:
                    var r = FolderOps.TransferAs(it.Target, output, Path.GetFileName(it.Target.TrimEnd('\\')), TransferMode.Copy);
                    if (!r.Ok) failed.Add((it.Target, r.Error));
                    break;
            }
        }
        return failed;
    }

    /// <summary>파일 이름에 쓸 수 없는 글자를 _로 바꾼다.</summary>
    public static string SafeName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var s = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return s.Length == 0 ? "_" : s;
    }
}
