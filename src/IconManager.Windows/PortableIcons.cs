namespace IconManager.Windows;

/// <summary>
/// Портативные иконки для съёмных носителей (флешек и т.п.): иконка копируется рядом с папкой или ярлыком,
/// чтобы она переезжала вместе с носителем на другой компьютер.
/// </summary>
public static class PortableIcons
{
    /// <summary>Имя скрытого файла иконки внутри папки на съёмном носителе.</summary>
    public const string FolderIconFileName = ".iconmanager.ico";

    /// <summary>Суффикс скрытого файла иконки рядом с ярлыком: &lt;имя_ярлыка&gt;.iconmanager.ico.</summary>
    public const string ShortcutIconSuffix = ".iconmanager.ico";

    /// <summary>
    /// Находится ли путь на съёмном диске (DriveType.Removable). Для сетевых, несуществующих
    /// и системных путей возвращает false.
    /// </summary>
    public static bool IsRemovablePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()));
            if (full.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return false;
            }

            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root) || root.Length < 3)
            {
                return false;
            }

            var drive = new DriveInfo(root);
            return drive.DriveType == DriveType.Removable;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Путь к скрытому файлу портативной иконки для ярлыка (в папке ярлыка).</summary>
    public static string GetShortcutIconPath(string shortcutPath)
    {
        var full = Path.GetFullPath(shortcutPath);
        var directory = Path.GetDirectoryName(full) ?? string.Empty;
        var baseName = Path.GetFileNameWithoutExtension(full);
        return Path.Combine(directory, baseName + ShortcutIconSuffix);
    }

    /// <summary>Путь к скрытому файлу портативной иконки внутри папки.</summary>
    public static string GetFolderIconPath(string folderPath) =>
        Path.Combine(Path.GetFullPath(folderPath), FolderIconFileName);

    /// <summary>Копирует иконку в целевой файл (скрытый + системный), перезаписывая прежний.</summary>
    internal static void CopyHiddenIcon(string sourceIco, string destinationIco)
    {
        if (string.Equals(Path.GetFullPath(sourceIco), Path.GetFullPath(destinationIco), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            if (File.Exists(destinationIco))
            {
                File.SetAttributes(destinationIco, FileAttributes.Normal);
            }

            File.Copy(sourceIco, destinationIco, overwrite: true);

            try
            {
                File.SetAttributes(destinationIco, FileAttributes.Hidden | FileAttributes.System);
            }
            catch
            {
                // На некоторых файловых системах атрибуты могут не выставиться — иконка всё равно работает.
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Не удалось скопировать иконку рядом с элементом: {ex.Message}", ex);
        }
    }

    /// <summary>Удаляет служебный файл портативной иконки, если он есть (ошибки игнорируются).</summary>
    internal static void TryDeleteHiddenIcon(string iconPath)
    {
        try
        {
            if (!File.Exists(iconPath))
            {
                return;
            }

            File.SetAttributes(iconPath, FileAttributes.Normal);
            File.Delete(iconPath);
        }
        catch
        {
            // Уборка не должна мешать основной операции.
        }
    }
}
