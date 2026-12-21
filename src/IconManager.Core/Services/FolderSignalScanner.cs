using IconManager.Core.Models;

namespace IconManager.Core.Services;

/// <summary>
/// Собирает сигналы содержимого папки: расширения файлов верхнего уровня, наличие .git
/// и исполняемые файлы, из которых можно взять готовую иконку.
/// </summary>
public static class FolderSignalScanner
{
    private const int MaxFilesToScan = 500;
    private const int MaxExecutables = 8;

    /// <summary>Служебные exe, которые не стоит предлагать в качестве иконки папки.</summary>
    private static readonly string[] IgnoredExecutablePrefixes =
    [
        "unins", "uninstall", "setup", "install", "update", "updater", "upgrade",
        "crash", "report", "helper", "vc_redist", "vcredist", "dxsetup", "dotnet-runtime",
        "7z", "winrar", "installer",
    ];

    /// <summary>
    /// Сканирует папку. Если передан <paramref name="shortcutTargetResolver"/>, ярлыки (.lnk) верхнего уровня
    /// тоже учитываются: ярлык, ведущий на EXE, предлагается как исполняемый файл для иконки.
    /// </summary>
    public static FolderSignals Scan(string folderPath, Func<string, string?>? shortcutTargetResolver = null)
    {
        try
        {
            if (!Directory.Exists(folderPath))
            {
                return FolderSignals.Empty;
            }

            var hasGit = Directory.Exists(Path.Combine(folderPath, ".git")) || File.Exists(Path.Combine(folderPath, ".git"));
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var executables = new List<string>();
            var seenExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var scanned = 0;

            foreach (var file in Directory.EnumerateFiles(folderPath, "*", SearchOption.TopDirectoryOnly))
            {
                if (++scanned > MaxFilesToScan)
                {
                    break;
                }

                var extension = Path.GetExtension(file);
                if (string.IsNullOrEmpty(extension))
                {
                    continue;
                }

                extension = extension.ToLowerInvariant();
                counts[extension] = counts.TryGetValue(extension, out var count) ? count + 1 : 1;

                if (extension == ".exe" && !IsIgnoredExecutable(Path.GetFileName(file)))
                {
                    if (seenExecutables.Add(file))
                    {
                        executables.Add(file);
                    }
                }
                else if (extension == ".lnk" && shortcutTargetResolver is not null)
                {
                    var target = TryResolveShortcutTarget(shortcutTargetResolver, file);
                    if (target is not null &&
                        string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(target) &&
                        !IsIgnoredExecutable(Path.GetFileName(target)) &&
                        seenExecutables.Add(target))
                    {
                        executables.Add(target);
                    }
                }
            }

            return new FolderSignals(counts, hasGit, OrderExecutables(executables, folderPath));
        }
        catch
        {
            return FolderSignals.Empty;
        }
    }

    private static string? TryResolveShortcutTarget(Func<string, string?> resolver, string shortcutPath)
    {
        try
        {
            var target = resolver(shortcutPath);
            return string.IsNullOrWhiteSpace(target) ? null : target;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsIgnoredExecutable(string fileName)
    {
        var name = fileName.ToLowerInvariant();
        foreach (var prefix in IgnoredExecutablePrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Сортирует exe: сначала файл, название которого похоже на имя папки,
    /// затем более короткие имена. Установщики уже отфильтрованы.
    /// </summary>
    private static IReadOnlyList<string> OrderExecutables(List<string> executables, string folderPath)
    {
        if (executables.Count <= 1)
        {
            return executables;
        }

        var folderName = NameNormalizer.NormalizeWord(Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        return executables
            .OrderByDescending(path =>
            {
                var name = NameNormalizer.NormalizeWord(Path.GetFileNameWithoutExtension(path));
                if (folderName.Length == 0 || name.Length == 0)
                {
                    return 0.0;
                }

                if (name == folderName)
                {
                    return 1.0;
                }

                return NameNormalizer.Similarity(name, folderName);
            })
            .ThenBy(path => Path.GetFileName(path).Length)
            .ThenBy(path => Path.GetFileName(path), StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxExecutables)
            .ToList();
    }
}
