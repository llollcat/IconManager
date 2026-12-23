namespace IconManager.Core.Services;

/// <summary>Разбор аргументов командной строки, приходящих из контекстного меню Проводника.</summary>
public static class ContextMenuArguments
{
    public const string ContextMenuFlag = "--context-menu";

    /// <summary>
    /// Извлекает пути существующих папок и ярлыков (.lnk) из аргументов запуска.
    /// Поддерживает несколько путей, флаг "--context-menu" и "--context-menu=&lt;путь&gt;".
    /// </summary>
    public static IReadOnlyList<string> ExtractFolders(IEnumerable<string>? args)
    {
        var result = new List<string>();
        if (args is null)
        {
            return result;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawArg in args)
        {
            if (string.IsNullOrWhiteSpace(rawArg))
            {
                continue;
            }

            var arg = rawArg.Trim();

            if (arg.StartsWith(ContextMenuFlag + "=", StringComparison.OrdinalIgnoreCase))
            {
                arg = arg[(ContextMenuFlag.Length + 1)..].Trim();
            }
            else if (arg.Equals(ContextMenuFlag, StringComparison.OrdinalIgnoreCase) || arg.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            arg = arg.Trim().Trim('"').Trim();
            if (arg.Length == 0 || arg.StartsWith("-", StringComparison.Ordinal))
            {
                continue;
            }

            if (RecycleBin.IsRecycleBinPath(arg))
            {
                // Для Корзины Windows предложение изменить иконку не показывается.
                continue;
            }

            try
            {
                var isShortcut = string.Equals(Path.GetExtension(arg), ".lnk", StringComparison.OrdinalIgnoreCase);
                if (!Directory.Exists(arg) && !(isShortcut && File.Exists(arg)))
                {
                    continue;
                }

                var full = Path.GetFullPath(arg);
                if (full.Length > 3)
                {
                    full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }

                if (seen.Add(full))
                {
                    result.Add(full);
                }
            }
            catch
            {
                // Некорректный путь пропускаем.
            }
        }

        return result;
    }
}
