namespace IconManager.Core.Services;

/// <summary>
/// Определение служебных папок Корзины Windows: для них смена иконки не предлагается.
/// </summary>
public static class RecycleBin
{
    /// <summary>CLSID виртуальной папки «Корзина».</summary>
    public const string Clsid = "{645FF040-5081-101B-9F08-00AA002F954E}";

    /// <summary>GUID известной папки Recycle Bin (FOLDERID_RecycleBinFolder).</summary>
    public const string KnownFolderId = "{B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC}";

    /// <summary>Имя виртуальной папки в пространстве имён оболочки.</summary>
    public const string ShellName = "shell:RecycleBinFolder";

    private static readonly string[] RecycleSegments = ["$Recycle.Bin", "RECYCLER", "RECYCLED"];

    /// <summary>Является ли путь (или аргумент оболочки) Корзиной Windows или её хранилищем.</summary>
    public static bool IsRecycleBinPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var raw = path.Trim().Trim('"').Trim();
        if (raw.Length == 0)
        {
            return false;
        }

        if (raw.Contains(Clsid, StringComparison.OrdinalIgnoreCase) ||
            raw.Contains(KnownFolderId, StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith(ShellName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var normalized = raw.Replace('/', '\\');
        foreach (var segment in normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var recycleSegment in RecycleSegments)
            {
                if (string.Equals(segment, recycleSegment, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
