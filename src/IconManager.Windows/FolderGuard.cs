using IconManager.Core.Services;

namespace IconManager.Windows;

/// <summary>Результат проверки папки перед изменением её иконки.</summary>
public sealed record FolderGuardResult(bool CanModify, string? BlockReason = null, string? Warning = null)
{
    public static FolderGuardResult Ok { get; } = new(true);
}

/// <summary>
/// Проверка особых папок: корни дисков, системные и служебные папки изменять нельзя;
/// для папок в OneDrive и сетевых папок выдаётся предупреждение.
/// </summary>
public static class FolderGuard
{
    private const string OneDriveWarning =
        "Папка находится в OneDrive: синхронизация может временно скрывать пользовательскую иконку.";

    private const string NetworkWarning =
        "Сетевая папка: иконка может отображаться с задержкой или не отображаться на других компьютерах.";

    /// <summary>Проверяет путь папки (без обращения к диску).</summary>
    public static FolderGuardResult Check(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return new FolderGuardResult(false, "Пустой путь к папке.");
        }

        if (folderPath.Contains('\0'))
        {
            return new FolderGuardResult(false, "Некорректный путь к папке.");
        }

        if (RecycleBin.IsRecycleBinPath(folderPath))
        {
            return new FolderGuardResult(false, "Корзина Windows — служебная папка, для неё изменение иконки не предлагается.");
        }

        string full;
        try
        {
            full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folderPath.Trim()));
        }
        catch
        {
            return new FolderGuardResult(false, "Некорректный путь к папке.");
        }

        return CheckFullPath(full);
    }

    /// <summary>
    /// Проверяет ярлык Windows (.lnk) перед изменением его иконки. В отличие от папок,
    /// ярлыки на рабочем столе и в меню «Пуск» пользователя изменять можно; защищены только
    /// ярлыки в системных каталогах, Program Files и ProgramData.
    /// </summary>
    public static FolderGuardResult CheckShortcut(string shortcutPath)
    {
        if (string.IsNullOrWhiteSpace(shortcutPath))
        {
            return new FolderGuardResult(false, "Пустой путь к ярлыку.");
        }

        if (shortcutPath.Contains('\0'))
        {
            return new FolderGuardResult(false, "Некорректный путь к ярлыку.");
        }

        string full;
        try
        {
            full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(shortcutPath.Trim()));
        }
        catch
        {
            return new FolderGuardResult(false, "Некорректный путь к ярлыку.");
        }

        if (!string.Equals(Path.GetExtension(full), ".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return new FolderGuardResult(false, "Файл не является ярлыком Windows (.lnk).");
        }

        if (!File.Exists(full))
        {
            return new FolderGuardResult(false, $"Ярлык не найден: {full}");
        }

        if (IsUnderSystemDirectory(full))
        {
            return new FolderGuardResult(false, "Ярлыки в папках Windows, Program Files и ProgramData защищены — выберите другой ярлык.");
        }

        if (full.StartsWith(@"\\", StringComparison.Ordinal) && !full.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return new FolderGuardResult(true, Warning: NetworkWarning);
        }

        if (IsUnderOneDrive(full))
        {
            return new FolderGuardResult(true, Warning: OneDriveWarning);
        }

        try
        {
            if ((File.GetAttributes(full) & FileAttributes.ReadOnly) != 0)
            {
                return new FolderGuardResult(false, "Ярлык защищён от записи (атрибут «Только чтение»).");
            }
        }
        catch
        {
            // Если атрибуты не читаются, ошибка проявится при записи.
        }

        return FolderGuardResult.Ok;
    }

    private static FolderGuardResult CheckFullPath(string fullPath)
    {
        var trimmed = TrimTrailingSeparators(fullPath);

        if (RecycleBin.IsRecycleBinPath(trimmed))
        {
            return new FolderGuardResult(false, "Корзина Windows — служебная папка, для неё изменение иконки не предлагается.");
        }

        // Сетевые пути: \\server\share или \\server\share\folder
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) && !trimmed.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            if (IsNetworkShareRoot(trimmed))
            {
                return new FolderGuardResult(false, "Корень сетевой папки (шары) — выбрать вложенную папку.");
            }

            return new FolderGuardResult(true, Warning: NetworkWarning);
        }

        // Корень диска: C:\
        var root = Path.GetPathRoot(fullPath);
        if (!string.IsNullOrEmpty(root) && string.Equals(trimmed, TrimTrailingSeparators(root), StringComparison.OrdinalIgnoreCase))
        {
            return new FolderGuardResult(false, "Корень диска не поддерживает смену иконки — выберите папку на диске.");
        }

        if (IsSpecialFolderRoot(trimmed))
        {
            return new FolderGuardResult(false, "Это системная или служебная папка Windows — её иконку изменить нельзя. Выберите вложенную папку.");
        }

        if (IsUnderSystemDirectory(trimmed))
        {
            return new FolderGuardResult(false, "Папки Windows, Program Files и ProgramData защищены — выберите другую папку.");
        }

        if (IsUnderOneDrive(trimmed))
        {
            return new FolderGuardResult(true, Warning: OneDriveWarning);
        }

        return FolderGuardResult.Ok;
    }

    private static string TrimTrailingSeparators(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (trimmed.Length == 0)
        {
            return path;
        }

        // Корень диска "C:\" не должен превращаться в "C:" (относительный путь к текущей папке диска).
        if (trimmed.Length == 2 && char.IsAsciiLetter(trimmed[0]) && trimmed[1] == ':')
        {
            return trimmed + Path.DirectorySeparatorChar;
        }

        return trimmed;
    }

    private static bool IsNetworkShareRoot(string uncPath)
    {
        // \\server\share → после \\ остаётся server\share (2 части); всё, что глубже — папка на шаре.
        var withoutPrefix = uncPath[2..];
        var parts = withoutPrefix.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 2;
    }

    private static bool IsSpecialFolderRoot(string trimmed)
    {
        foreach (var folder in GetSpecialFolderRoots())
        {
            if (string.Equals(trimmed, folder, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> GetSpecialFolderRoots()
    {
        var folders = new List<string>();

        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            try
            {
                folders.Add(TrimTrailingSeparators(Path.GetFullPath(path)));
            }
            catch
            {
                // Некорректный путь пропускаем.
            }
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Add(profile);
        Add(Path.Combine(profile, "Downloads"));
        Add(Path.Combine(profile, "OneDrive"));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.Favorites));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        Add(Environment.GetEnvironmentVariable("OneDrive"));
        Add(Environment.GetEnvironmentVariable("OneDriveCommercial"));
        Add(Environment.GetEnvironmentVariable("OneDriveConsumer"));

        return folders.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsUnderSystemDirectory(string trimmed)
    {
        var systemDirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        };

        foreach (var dir in systemDirs)
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                continue;
            }

            if (IsSameOrUnder(trimmed, TrimTrailingSeparators(Path.GetFullPath(dir))))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsUnderOneDrive(string trimmed)
    {
        var candidates = new[]
        {
            Environment.GetEnvironmentVariable("OneDrive"),
            Environment.GetEnvironmentVariable("OneDriveCommercial"),
            Environment.GetEnvironmentVariable("OneDriveConsumer"),
        };

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            string root;
            try
            {
                root = TrimTrailingSeparators(Path.GetFullPath(candidate));
            }
            catch
            {
                continue;
            }

            if (IsSameOrUnder(trimmed, root))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsSameOrUnder(string path, string directory)
    {
        if (string.Equals(path, directory, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Полный путь к папке для записи в desktop.ini и уведомлений оболочки.</summary>
    public static string NormalizeFolderPath(string folderPath)
    {
        var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folderPath.Trim()));
        var trimmed = TrimTrailingSeparators(full);
        return trimmed.Length == 0 ? full : trimmed;
    }
}
