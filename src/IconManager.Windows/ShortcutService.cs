using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using IconManager.Core.Services;

namespace IconManager.Windows;

/// <summary>Ошибка чтения или изменения ярлыка (.lnk).</summary>
public sealed class ShortcutException : Exception
{
    public ShortcutException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }
}

/// <summary>Сведения о ярлыке Windows (.lnk).</summary>
public sealed record ShortcutInfo(
    string ShortcutPath,
    string TargetPath,
    string Arguments,
    string WorkingDirectory,
    string IconPath,
    int IconIndex)
{
    /// <summary>У ярлыка задана собственная иконка (а не иконка цели по умолчанию).</summary>
    public bool HasCustomIcon => !string.IsNullOrWhiteSpace(IconPath);
}

public sealed record ShortcutIconRemovalResult(bool HadCustomIcon);

/// <summary>
/// Чтение и изменение ярлыков Windows (.lnk) через COM-интерфейсы IShellLinkW/IPersistFile:
/// определение цели ярлыка, установка своей иконки и возврат стандартной.
/// </summary>
public static class ShortcutService
{
    private const int MaxShortcutDepth = 4;
    private const int StgmRead = 0;
    private const int MaxPath = 1024;

    /// <summary>Является ли путь ярлыком Windows по расширению (без обращения к диску).</summary>
    public static bool IsShortcutPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return string.Equals(Path.GetExtension(path.Trim()), ".lnk", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Читает сведения о ярлыке. Возвращает null, если файл не является корректным ярлыком.</summary>
    public static ShortcutInfo? Resolve(string shortcutPath)
    {
        if (string.IsNullOrWhiteSpace(shortcutPath))
        {
            return null;
        }

        string full;
        try
        {
            full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(shortcutPath.Trim()));
        }
        catch
        {
            return null;
        }

        if (!IsShortcutPath(full) || !File.Exists(full))
        {
            return null;
        }

        var info = ReadSingle(full);
        if (info is null)
        {
            return null;
        }

        // Ярлык может вести на другой ярлык — разворачиваем цепочку (до нескольких уровней).
        var target = info.TargetPath;
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { full };
        for (var depth = 0; depth < MaxShortcutDepth && IsShortcutPath(target) && File.Exists(target); depth++)
        {
            if (!visited.Add(target))
            {
                break;
            }

            var next = ReadSingle(target);
            if (next is null || string.IsNullOrWhiteSpace(next.TargetPath))
            {
                break;
            }

            target = next.TargetPath;
        }

        return info with { TargetPath = target };
    }

    /// <summary>Возвращает путь к цели ярлыка (или null, если ярлык не прочитан).</summary>
    public static string? TryResolveTarget(string shortcutPath)
    {
        var info = Resolve(shortcutPath);
        return string.IsNullOrWhiteSpace(info?.TargetPath) ? null : info.TargetPath;
    }

    /// <summary>Текущая собственная иконка ярлыка. Если её нет, возвращает false.</summary>
    public static bool TryGetCurrentIcon(string shortcutPath, out string iconPath, out int iconIndex)
    {
        iconPath = string.Empty;
        iconIndex = 0;

        var info = Resolve(shortcutPath);
        if (info is null || !info.HasCustomIcon)
        {
            return false;
        }

        iconPath = info.IconPath;
        iconIndex = info.IconIndex;
        return true;
    }

    /// <summary>
    /// Устанавливает ярлыку собственную иконку из файла .ico.
    /// На съёмном носителе (или при <paramref name="portable"/> = true) иконка копируется в скрытый файл
    /// рядом с ярлыком (&lt;имя&gt;.iconmanager.ico), чтобы она хранилась на том же носителе.
    /// </summary>
    public static void SetIcon(string shortcutPath, string icoPath, int index = 0, bool? portable = null)
    {
        var fullShortcut = NormalizeShortcutPath(shortcutPath);
        var guard = FolderGuard.CheckShortcut(fullShortcut);
        if (!guard.CanModify)
        {
            throw new ShortcutException(guard.BlockReason ?? "Изменение иконки этого ярлыка невозможно.");
        }

        string fullIco;
        try
        {
            fullIco = Path.GetFullPath(icoPath);
        }
        catch (Exception ex)
        {
            throw new ShortcutException($"Некорректный путь к файлу иконки: {icoPath}", ex);
        }

        if (!File.Exists(fullIco))
        {
            throw new ShortcutException($"Файл иконки не найден: {fullIco}");
        }

        var usePortable = portable ?? PortableIcons.IsRemovablePath(fullShortcut);
        var portableIco = PortableIcons.GetShortcutIconPath(fullShortcut);
        var iconForShortcut = fullIco;
        if (usePortable)
        {
            try
            {
                PortableIcons.CopyHiddenIcon(fullIco, portableIco);
            }
            catch (IOException ex)
            {
                throw new ShortcutException($"Не удалось сохранить иконку рядом с ярлыком «{Path.GetFileName(fullShortcut)}»: {ex.Message}", ex);
            }

            iconForShortcut = portableIco;
        }

        try
        {
            var link = (IShellLinkW)new ShellLink();
            try
            {
                ((IPersistFile)link).Load(fullShortcut, StgmRead);
                link.SetIconLocation(iconForShortcut, index);
                ((IPersistFile)link).Save(fullShortcut, true);
            }
            finally
            {
                ReleaseComObject(link);
            }
        }
        catch (ShortcutException)
        {
            throw;
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException or InvalidCastException)
        {
            throw new ShortcutException($"Не удалось изменить иконку ярлыка «{Path.GetFileName(fullShortcut)}»: {ex.Message}", ex);
        }

        if (!usePortable)
        {
            // Если раньше иконка ярлыка хранилась рядом с ним — убираем служебный файл.
            PortableIcons.TryDeleteHiddenIcon(portableIco);
        }

        NativeMethods.NotifyFileUpdated(fullShortcut);
    }

    /// <summary>Возвращает ярлыку стандартную иконку (очищает собственную иконку ярлыка).</summary>
    public static ShortcutIconRemovalResult RemoveIcon(string shortcutPath, bool throwOnGuardError = false)
    {
        var fullShortcut = NormalizeShortcutPath(shortcutPath);
        var guard = FolderGuard.CheckShortcut(fullShortcut);
        if (!guard.CanModify)
        {
            if (throwOnGuardError)
            {
                throw new ShortcutException(guard.BlockReason ?? "Изменение иконки этого ярлыка невозможно.");
            }

            return new ShortcutIconRemovalResult(false);
        }

        var hadCustomIcon = false;
        var referencesPortableIcon = false;
        try
        {
            var link = (IShellLinkW)new ShellLink();
            try
            {
                ((IPersistFile)link).Load(fullShortcut, StgmRead);
                var buffer = new StringBuilder(MaxPath);
                link.GetIconLocation(buffer, buffer.Capacity, out _);
                var previousIcon = buffer.ToString();
                hadCustomIcon = previousIcon.Length > 0 && !string.IsNullOrWhiteSpace(previousIcon);
                referencesPortableIcon = hadCustomIcon &&
                    string.Equals(
                        previousIcon.Trim(),
                        PortableIcons.GetShortcutIconPath(fullShortcut),
                        StringComparison.OrdinalIgnoreCase);
                if (hadCustomIcon)
                {
                    link.SetIconLocation(string.Empty, 0);
                    ((IPersistFile)link).Save(fullShortcut, true);
                }
            }
            finally
            {
                ReleaseComObject(link);
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException or InvalidCastException)
        {
            if (throwOnGuardError)
            {
                throw new ShortcutException($"Не удалось вернуть стандартную иконку ярлыка «{Path.GetFileName(fullShortcut)}»: {ex.Message}", ex);
            }

            return new ShortcutIconRemovalResult(false);
        }

        if (referencesPortableIcon)
        {
            PortableIcons.TryDeleteHiddenIcon(PortableIcons.GetShortcutIconPath(fullShortcut));
        }

        if (hadCustomIcon)
        {
            NativeMethods.NotifyFileUpdated(fullShortcut);
        }

        return new ShortcutIconRemovalResult(hadCustomIcon);
    }

    private static string NormalizeShortcutPath(string shortcutPath)
    {
        if (string.IsNullOrWhiteSpace(shortcutPath))
        {
            throw new ShortcutException("Не указан путь к ярлыку.");
        }

        try
        {
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(shortcutPath.Trim()));
        }
        catch (Exception ex)
        {
            throw new ShortcutException($"Некорректный путь к ярлыку: {shortcutPath}", ex);
        }
    }

    private static ShortcutInfo? ReadSingle(string fullShortcutPath)
    {
        try
        {
            var link = (IShellLinkW)new ShellLink();
            try
            {
                ((IPersistFile)link).Load(fullShortcutPath, StgmRead);

                var path = new StringBuilder(MaxPath);
                link.GetPath(path, path.Capacity, IntPtr.Zero, 0);

                var arguments = new StringBuilder(MaxPath);
                link.GetArguments(arguments, arguments.Capacity);

                var workingDirectory = new StringBuilder(MaxPath);
                link.GetWorkingDirectory(workingDirectory, workingDirectory.Capacity);

                var iconPath = new StringBuilder(MaxPath);
                link.GetIconLocation(iconPath, iconPath.Capacity, out var iconIndex);

                return new ShortcutInfo(
                    fullShortcutPath,
                    path.ToString(),
                    arguments.ToString(),
                    workingDirectory.ToString(),
                    iconPath.ToString(),
                    iconIndex);
            }
            finally
            {
                ReleaseComObject(link);
            }
        }
        catch
        {
            return null;
        }
    }

    private static void ReleaseComObject(object comObject)
    {
        try
        {
            Marshal.FinalReleaseComObject(comObject);
        }
        catch
        {
            // Освобождение COM-объекта не должно ронять операцию.
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);

        void GetIDList(out IntPtr ppidl);

        void SetIDList(IntPtr pidl);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);

        void GetHotkey(out ushort pwHotkey);

        void SetHotkey(ushort wHotkey);

        void GetShowCmd(out int piShowCmd);

        void SetShowCmd(int iShowCmd);

        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);

        void Resolve(IntPtr hwnd, uint fFlags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
