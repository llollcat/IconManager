namespace IconManager.Core.Services;

/// <summary>Значение ключа IconResource из desktop.ini: путь к .ico и индекс значка.</summary>
public readonly record struct IconResourceValue(string Path, int Index, string Raw)
{
    public static IconResourceValue Parse(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return new IconResourceValue(string.Empty, 0, string.Empty);
        }

        var path = text;
        var index = 0;
        var lastComma = text.LastIndexOf(',');
        if (lastComma > 0)
        {
            var indexPart = text[(lastComma + 1)..].Trim();
            if (int.TryParse(indexPart, out var parsedIndex))
            {
                index = parsedIndex;
                path = text[..lastComma].Trim();
            }
        }

        path = path.Trim().Trim('"').Trim();
        return new IconResourceValue(path, index, text);
    }

    public static string Format(string path, int index) => $"{path},{index}";
}

/// <summary>Планирование починки устаревших путей к иконкам после переноса библиотеки.</summary>
public static class LibraryPathRepair
{
    /// <summary>
    /// Пытается подобрать новый путь к .ico:
    /// 1) путь внутри старой библиотеки переносится в новую;
    /// 2) если файл по старому пути отсутствует, ищется файл с тем же именем в текущей папке icons.
    /// </summary>
    public static bool TryRemapIconPath(
        string currentIconPath,
        string? oldLibraryRoot,
        string newLibraryRoot,
        string newIconsDirectory,
        out string newIconPath)
    {
        newIconPath = currentIconPath;

        if (string.IsNullOrWhiteSpace(currentIconPath))
        {
            return false;
        }

        // 1. Перенос по префиксу старой библиотеки
        if (!string.IsNullOrWhiteSpace(oldLibraryRoot))
        {
            try
            {
                var oldFull = Path.GetFullPath(oldLibraryRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var currentFull = Path.GetFullPath(currentIconPath);

                if (IsUnderDirectory(currentFull, oldFull))
                {
                    var relative = Path.GetRelativePath(oldFull, currentFull);
                    var mapped = Path.Combine(Path.GetFullPath(newLibraryRoot), relative);
                    if (File.Exists(mapped))
                    {
                        if (string.Equals(currentFull, mapped, StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        newIconPath = mapped;
                        return true;
                    }
                }
            }
            catch
            {
                // Некорректный путь — пробуем запасной вариант по имени файла.
            }
        }

        // 2. Файл по старому пути не существует — ищем файл с тем же именем в новой библиотеке
        try
        {
            if (!File.Exists(currentIconPath))
            {
                var fileName = Path.GetFileName(currentIconPath);
                if (!string.IsNullOrEmpty(fileName))
                {
                    var candidate = Path.Combine(newIconsDirectory, fileName);
                    if (File.Exists(candidate))
                    {
                        newIconPath = candidate;
                        return true;
                    }
                }
            }
        }
        catch
        {
            // Игнорируем некорректные пути.
        }

        return false;
    }

    private static bool IsUnderDirectory(string fullPath, string directory)
    {
        var dirWithSeparator = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(dirWithSeparator, StringComparison.OrdinalIgnoreCase);
    }
}
