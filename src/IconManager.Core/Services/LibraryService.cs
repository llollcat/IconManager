using System.Text;
using System.Text.Json;
using IconManager.Core.Models;

namespace IconManager.Core.Services;

public sealed record LibraryMoveResult(
    string OldPath,
    string NewPath,
    int MovedIcons,
    int MovedSvg,
    int Entries);

/// <summary>
/// Библиотека иконок: icons\*.ico, svg\*.svg, default\*.ico и library.json.
/// Никакой базы данных: library.json — простой список файлов библиотеки.
/// Индексируются все .ico внутри папки библиотеки, включая пользовательские подпапки.
/// </summary>
public sealed class LibraryService
{
    private readonly object _sync = new();
    private readonly Logger? _logger;

    public string LibraryPath { get; private set; }
    public string IconsDirectory => Path.Combine(LibraryPath, "icons");
    public string SvgDirectory => Path.Combine(LibraryPath, "svg");

    /// <summary>Папка с иконками по умолчанию (встроенный набор, материализованный на диск).</summary>
    public string DefaultDirectory => Path.Combine(LibraryPath, "default");

    public string IndexFilePath => Path.Combine(LibraryPath, "library.json");

    public string DefaultManifestPath => Path.Combine(DefaultDirectory, "index.json");

    public LibraryService(string libraryPath, Logger? logger = null)
    {
        LibraryPath = NormalizeRoot(libraryPath);
        _logger = logger;
    }

    public void ChangeRoot(string newLibraryPath)
    {
        lock (_sync)
        {
            LibraryPath = NormalizeRoot(newLibraryPath);
        }
    }

    public void EnsureCreated()
    {
        lock (_sync)
        {
            Directory.CreateDirectory(LibraryPath);
            Directory.CreateDirectory(IconsDirectory);
            Directory.CreateDirectory(SvgDirectory);
            Directory.CreateDirectory(DefaultDirectory);
        }
    }

    /// <summary>Загружает список файлов библиотеки (при отсутствии/ошибке — пустой список).</summary>
    public IReadOnlyList<LibraryEntry> LoadEntries()
    {
        lock (_sync)
        {
            return LoadEntriesCore(LibraryPath);
        }
    }

    /// <summary>Добавляет иконку в библиотеку (или обновляет существующий вариант) и сохраняет library.json.</summary>
    public LibraryEntry AddIcon(CatalogIcon icon, IconStyle style, string colorHex, string svgContent, byte[] icoBytes)
    {
        lock (_sync)
        {
            EnsureCreated();

            var color = ColorHex.Normalize(colorHex);
            var brandHex = ColorHex.Normalize(icon.Hex);
            var fileBase = GetFileBaseName(icon.Source, icon.Slug, style, color, brandHex);
            var icoRel = $"icons/{fileBase}.ico";
            var svgRel = $"svg/{icon.Source}-{icon.Slug}.svg";

            var icoFull = ResolveRelative(LibraryPath, icoRel);
            var svgFull = ResolveRelative(LibraryPath, svgRel);
            Directory.CreateDirectory(Path.GetDirectoryName(svgFull)!);
            Directory.CreateDirectory(Path.GetDirectoryName(icoFull)!);

            File.WriteAllText(svgFull, svgContent, new UTF8Encoding(false));
            File.WriteAllBytes(icoFull, icoBytes);

            var entries = LoadEntriesCore(LibraryPath).ToList();
            entries.RemoveAll(e => string.Equals(e.IcoFile, icoRel, StringComparison.OrdinalIgnoreCase));
            var entry = new LibraryEntry
            {
                Slug = icon.Slug,
                Title = icon.Title,
                Source = icon.Source,
                Color = color,
                Style = style.ToKey(),
                IcoFile = icoRel,
                SvgFile = svgRel,
            };
            entries.Add(entry);
            entries = SortEntries(entries);
            SaveEntriesCore(LibraryPath, entries);

            _logger?.Info($"В библиотеку добавлена иконка {icoRel} ({icon.Title}, {style}, #{color}).");
            return entry;
        }
    }

    /// <summary>
    /// Добавляет свою иконку (файл или ресурс EXE/DLL): готовый .ico и, при наличии, исходный SVG.
    /// Файл получает уникальное имя, поэтому повторный импорт не перезаписывает прежний.
    /// </summary>
    public LibraryEntry AddCustomIcon(string title, string source, byte[] icoBytes, string? svgContent = null, string? origin = null)
    {
        if (icoBytes.Length == 0)
        {
            throw new ArgumentException("Пустые данные иконки.", nameof(icoBytes));
        }

        lock (_sync)
        {
            EnsureCreated();

            var displayTitle = string.IsNullOrWhiteSpace(title) ? "Своя иконка" : title.Trim();
            var slug = GetUniqueCustomSlug(displayTitle);
            var fileBase = $"{SanitizeFilePart(source, "ic")}-{slug}-native";
            var icoRel = $"icons/{fileBase}.ico";
            var svgRel = string.IsNullOrWhiteSpace(svgContent) ? string.Empty : $"svg/{fileBase}.svg";

            var icoFull = ResolveRelative(LibraryPath, icoRel);
            Directory.CreateDirectory(Path.GetDirectoryName(icoFull)!);
            File.WriteAllBytes(icoFull, icoBytes);

            if (!string.IsNullOrEmpty(svgRel))
            {
                var svgFull = ResolveRelative(LibraryPath, svgRel);
                Directory.CreateDirectory(Path.GetDirectoryName(svgFull)!);
                File.WriteAllText(svgFull, svgContent!, new UTF8Encoding(false));
            }

            var entries = LoadEntriesCore(LibraryPath).ToList();
            var entry = new LibraryEntry
            {
                Slug = slug,
                Title = displayTitle,
                Source = source,
                Color = string.Empty,
                Style = "native",
                IcoFile = icoRel,
                SvgFile = svgRel,
                Origin = origin,
            };
            entries.Add(entry);
            SaveEntriesCore(LibraryPath, SortEntries(entries));

            _logger?.Info($"В библиотеку добавлена своя иконка {icoRel} ({displayTitle}).");
            return entry;
        }
    }

    /// <summary>Удаляет запись и её файлы из библиотеки. SVG удаляется, если на него не ссылается другой вариант.</summary>
    public bool RemoveEntry(LibraryEntry entry)
    {
        lock (_sync)
        {
            var entries = LoadEntriesCore(LibraryPath).ToList();
            var removed = entries.RemoveAll(e => string.Equals(e.IcoFile, entry.IcoFile, StringComparison.OrdinalIgnoreCase)) > 0;
            if (!removed)
            {
                return false;
            }

            SaveEntriesCore(LibraryPath, entries);

            TryDeleteFile(ResolveRelative(LibraryPath, entry.IcoFile));
            var svgStillUsed = entries.Any(e => string.Equals(e.SvgFile, entry.SvgFile, StringComparison.OrdinalIgnoreCase));
            if (!svgStillUsed && !string.IsNullOrWhiteSpace(entry.SvgFile))
            {
                TryDeleteFile(ResolveRelative(LibraryPath, entry.SvgFile));
            }

            _logger?.Info($"Из библиотеки удалена иконка {entry.IcoFile}.");
            return true;
        }
    }

    /// <summary>Удаляет файл иконки, найденный при индексации (включая файлы вне library.json). Иконки по умолчанию не удаляются.</summary>
    public bool RemoveIcon(LibraryIcon icon)
    {
        lock (_sync)
        {
            if (icon.IsDefault)
            {
                return false;
            }

            var entry = icon.Entry ?? FindEntryByIco(icon.RelativePath);
            var removed = false;
            if (entry is not null)
            {
                removed = RemoveEntry(entry);
            }

            if (File.Exists(icon.FullPath))
            {
                TryDeleteFile(icon.FullPath);
                removed = true;
            }

            if (!string.IsNullOrWhiteSpace(icon.SvgPath) && File.Exists(icon.SvgPath))
            {
                TryDeleteFile(icon.SvgPath);
            }

            return removed;
        }
    }

    /// <summary>Находит запись library.json по относительному пути .ico.</summary>
    public LibraryEntry? FindEntryByIco(string relativeIcoPath)
    {
        lock (_sync)
        {
            var normalized = NormalizeRelative(relativeIcoPath);
            return LoadEntriesCore(LibraryPath)
                .FirstOrDefault(e => string.Equals(NormalizeRelative(e.IcoFile), normalized, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Находит существующий вариант иконки в библиотеке.</summary>
    public LibraryEntry? FindVariant(string source, string slug, IconStyle style, string colorHex, string brandHex)
    {
        lock (_sync)
        {
            var color = ColorHex.Normalize(colorHex);
            var fileBase = GetFileBaseName(source, slug, style, color, ColorHex.Normalize(brandHex));
            var icoRel = $"icons/{fileBase}.ico";
            return LoadEntriesCore(LibraryPath)
                .FirstOrDefault(e => string.Equals(e.IcoFile, icoRel, StringComparison.OrdinalIgnoreCase));
        }
    }

    public string ResolveIcoPath(LibraryEntry entry) => ResolveRelative(LibraryPath, entry.IcoFile);

    public string ResolveSvgPath(LibraryEntry entry) => ResolveRelative(LibraryPath, entry.SvgFile);

    /// <summary>
    /// Индексирует все .ico внутри библиотеки (корень, icons, default и любые пользовательские папки).
    /// Названия и метаданные берутся из library.json, манифеста default\index.json или из имени файла.
    /// </summary>
    public IReadOnlyList<LibraryIcon> IndexIcons()
    {
        lock (_sync)
        {
            var entries = LoadEntriesCore(LibraryPath);
            var byIco = new Dictionary<string, LibraryEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                byIco[NormalizeRelative(entry.IcoFile)] = entry;
            }

            var defaultManifest = LoadDefaultManifest();
            var result = new List<LibraryIcon>();

            foreach (var fullPath in SafeEnumerateFilesRecursive(LibraryPath, "*.ico"))
            {
                var relative = NormalizeRelative(Path.GetRelativePath(LibraryPath, fullPath));
                byIco.TryGetValue(relative, out var entry);

                var folder = NormalizeRelative(Path.GetDirectoryName(relative) ?? string.Empty);
                var isDefault = string.Equals(folder, "default", StringComparison.OrdinalIgnoreCase);
                var fileSlug = Path.GetFileNameWithoutExtension(fullPath);
                defaultManifest.TryGetValue(fileSlug, out var record);

                var title = !string.IsNullOrWhiteSpace(entry?.Title)
                    ? entry!.Title
                    : record is not null && !string.IsNullOrWhiteSpace(record.Title)
                        ? record.Title
                        : fileSlug;

                var source = entry?.Source
                    ?? (isDefault && record is not null ? IconSources.Bundled : IconSources.LibraryFile);

                var slug = !string.IsNullOrWhiteSpace(entry?.Slug)
                    ? entry!.Slug
                    : record is not null && !string.IsNullOrWhiteSpace(record.Slug)
                        ? record.Slug
                        : isDefault || entry is not null
                            ? fileSlug
                            : Path.ChangeExtension(relative, null).Replace('\\', '/');

                var svgPath = ResolveSvgFor(entry, fullPath);
                result.Add(new LibraryIcon
                {
                    FavoriteKey = LibraryIcon.MakeFavoriteKey(relative),
                    Title = title,
                    RelativePath = relative,
                    FullPath = fullPath,
                    SvgPath = svgPath,
                    Folder = folder,
                    Source = source,
                    Slug = slug,
                    IsCustom = entry?.IsCustom ?? false,
                    IsDefault = isDefault && record is not null,
                    Hex = ColorHex.Normalize(record?.Hex),
                    Keywords = record is null ? Array.Empty<string>() : record.Keywords,
                    Origin = entry?.Origin,
                    Entry = entry,
                });
            }

            return result
                .OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(i => i.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    /// <summary>Читает манифест default\index.json (slug → метаданные встроенной иконки).</summary>
    public IReadOnlyDictionary<string, DefaultIconRecord> LoadDefaultManifest()
    {
        lock (_sync)
        {
            var result = new Dictionary<string, DefaultIconRecord>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var path = DefaultManifestPath;
                if (!File.Exists(path))
                {
                    return result;
                }

                var json = File.ReadAllText(path, Encoding.UTF8);
                var records = JsonSerializer.Deserialize<List<DefaultIconRecord>>(json, JsonDefaults.Options) ?? new List<DefaultIconRecord>();
                foreach (var record in records)
                {
                    if (!string.IsNullOrWhiteSpace(record.Slug))
                    {
                        result[record.Slug.Trim()] = record;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn($"Не удалось прочитать манифест иконок по умолчанию: {ex.Message}");
            }

            return result;
        }
    }

    /// <summary>Тег варианта для имени файла: "glyph", "tile", "glyph-ffffff", "tile-ff5722".</summary>
    public static string GetVariantTag(IconStyle style, string colorHex, string brandHex)
    {
        var styleKey = style.ToKey();
        var color = ColorHex.Normalize(colorHex);
        var brand = ColorHex.Normalize(brandHex);
        return string.Equals(color, brand, StringComparison.OrdinalIgnoreCase)
            ? styleKey
            : $"{styleKey}-{color.ToLowerInvariant()}";
    }

    /// <summary>Базовое имя файла: &lt;source&gt;-&lt;slug&gt;-&lt;variantTag&gt; (например, si-github-tile).</summary>
    public static string GetFileBaseName(string source, string slug, IconStyle style, string colorHex, string brandHex)
    {
        var safeSource = SanitizeFilePart(source, "ic");
        var safeSlug = SanitizeFilePart(slug, "icon");
        return $"{safeSource}-{safeSlug}-{GetVariantTag(style, colorHex, brandHex)}";
    }

    public static string GetRelativeIcoPath(string source, string slug, IconStyle style, string colorHex, string brandHex) =>
        $"icons/{GetFileBaseName(source, slug, style, colorHex, brandHex)}.ico";

    public static string GetRelativeSvgPath(string source, string slug) =>
        $"svg/{SanitizeFilePart(source, "ic")}-{SanitizeFilePart(slug, "icon")}.svg";

    /// <summary>
    /// Переносит библиотеку в новую папку: копирует всё дерево (включая default и пользовательские папки),
    /// объединяет library.json, затем удаляет старые файлы.
    /// Уже применённые к папкам иконки продолжают ссылаться на старый путь — для них есть инструмент починки.
    /// </summary>
    public LibraryMoveResult MoveTo(string newLibraryPath)
    {
        lock (_sync)
        {
            var oldFull = LibraryPath;
            var newFull = NormalizeRoot(newLibraryPath);

            if (string.Equals(oldFull, newFull, StringComparison.OrdinalIgnoreCase))
            {
                return new LibraryMoveResult(oldFull, newFull, 0, 0, LoadEntriesCore(oldFull).Count);
            }

            if (IsSubPathOf(newFull, oldFull))
            {
                throw new InvalidOperationException("Новую папку библиотеки нельзя размещать внутри текущей папки библиотеки.");
            }

            if (IsSubPathOf(oldFull, newFull))
            {
                throw new InvalidOperationException("Новую папку библиотеки нельзя размещать над текущей папкой библиотеки.");
            }

            Directory.CreateDirectory(newFull);

            var oldEntries = LoadEntriesCore(oldFull);
            var newEntries = LoadEntriesCore(newFull);

            var movedIcons = 0;
            var movedSvg = 0;
            CopyTree(oldFull, newFull, ref movedIcons, ref movedSvg);

            var merged = new Dictionary<string, LibraryEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in newEntries)
            {
                merged[NormalizeRelative(entry.IcoFile)] = entry;
            }

            foreach (var entry in oldEntries)
            {
                merged[NormalizeRelative(entry.IcoFile)] = entry;
            }

            var allEntries = SortEntries(merged.Values.ToList());

            if (allEntries.Count > 0 || File.Exists(Path.Combine(newFull, "library.json")))
            {
                SaveEntriesCore(newFull, allEntries);
            }

            // Удаляем старые файлы только после успешного копирования.
            DeleteTree(oldFull);

            LibraryPath = newFull;
            _logger?.Info($"Библиотека перенесена: {oldFull} → {newFull} (иконок: {movedIcons}, svg: {movedSvg}).");

            return new LibraryMoveResult(oldFull, newFull, movedIcons, movedSvg, allEntries.Count);
        }
    }

    private static List<LibraryEntry> SortEntries(IEnumerable<LibraryEntry> entries) =>
        entries
            .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.Style, StringComparer.Ordinal)
            .ThenBy(e => e.Color, StringComparer.Ordinal)
            .ToList();

    private static List<LibraryEntry> LoadEntriesCore(string root)
    {
        var indexFile = Path.Combine(root, "library.json");
        try
        {
            if (!File.Exists(indexFile))
            {
                return new List<LibraryEntry>();
            }

            var json = File.ReadAllText(indexFile, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<LibraryEntry>>(json, JsonDefaults.Options) ?? new List<LibraryEntry>();
        }
        catch
        {
            return new List<LibraryEntry>();
        }
    }

    private static void SaveEntriesCore(string root, List<LibraryEntry> entries)
    {
        Directory.CreateDirectory(root);
        var indexFile = Path.Combine(root, "library.json");
        var json = JsonSerializer.Serialize(entries, JsonDefaults.Options);
        var temp = indexFile + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        File.Move(temp, indexFile, overwrite: true);
    }

    private static void CopyTree(string sourceRoot, string destinationRoot, ref int icons, ref int svg)
    {
        if (!Directory.Exists(sourceRoot))
        {
            return;
        }

        foreach (var source in SafeEnumerateFilesRecursive(sourceRoot, "*"))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var destination = Path.Combine(destinationRoot, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: true);

            var extension = Path.GetExtension(source);
            if (string.Equals(extension, ".ico", StringComparison.OrdinalIgnoreCase))
            {
                icons++;
            }
            else if (string.Equals(extension, ".svg", StringComparison.OrdinalIgnoreCase))
            {
                svg++;
            }
        }
    }

    private static IEnumerable<string> SafeEnumerateFilesRecursive(string root, string pattern)
    {
        if (!Directory.Exists(root))
        {
            return Array.Empty<string>();
        }

        try
        {
            return Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}desktop.ini", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private string GetUniqueCustomSlug(string title)
    {
        var baseSlug = SanitizeFilePart(title, "icon");
        if (baseSlug == "icon" || baseSlug.Length < 3)
        {
            baseSlug = "icon-" + StableHash(title);
        }

        var slug = baseSlug;
        var counter = 2;
        while (File.Exists(Path.Combine(IconsDirectory, $"{SanitizeFilePart(IconSources.OwnFile, "ic")}-{slug}-native.ico")) ||
               File.Exists(Path.Combine(IconsDirectory, $"{SanitizeFilePart(IconSources.Executable, "ic")}-{slug}-native.ico")) ||
               File.Exists(Path.Combine(IconsDirectory, $"file-{slug}-native.ico")) ||
               File.Exists(Path.Combine(IconsDirectory, $"exe-{slug}-native.ico")))
        {
            slug = $"{baseSlug}-{counter++}";
        }

        return slug;
    }

    private static string StableHash(string value)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (var c in value)
            {
                hash ^= c;
                hash *= 16777619;
            }

            return hash.ToString("x8");
        }
    }

    private static string? ResolveSvgFor(LibraryEntry? entry, string icoFullPath)
    {
        if (entry is not null && !string.IsNullOrWhiteSpace(entry.SvgFile))
        {
            var full = ResolveRelative(Path.GetDirectoryName(Path.GetDirectoryName(icoFullPath))!, entry.SvgFile);
            if (File.Exists(full))
            {
                return full;
            }
        }

        var sibling = Path.ChangeExtension(icoFullPath, ".svg");
        return File.Exists(sibling) ? sibling : null;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }
        catch
        {
            // Игнорируем: файл может быть занят или уже удалён.
        }
    }

    private static void DeleteTree(string root)
    {
        try
        {
            if (!Directory.Exists(root))
            {
                return;
            }

            foreach (var file in SafeEnumerateFilesRecursive(root, "*"))
            {
                TryDeleteFile(file);
            }

            foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                         .OrderByDescending(d => d.Length))
            {
                try
                {
                    File.SetAttributes(directory, FileAttributes.Directory);
                    if (!Directory.EnumerateFileSystemEntries(directory).Any())
                    {
                        Directory.Delete(directory, recursive: false);
                    }
                }
                catch
                {
                    // Игнорируем.
                }
            }

            File.SetAttributes(root, FileAttributes.Directory);
            if (!Directory.EnumerateFileSystemEntries(root).Any())
            {
                Directory.Delete(root, recursive: false);
            }
        }
        catch
        {
            // Уборка не должна ронять приложение.
        }
    }

    private static string NormalizeRoot(string path)
    {
        var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()));
        return full.Length > 3 ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    private static string NormalizeRelative(string relative) =>
        relative.Replace('\\', '/').Trim('/');

    private static string ResolveRelative(string root, string relative) =>
        Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));

    private static bool IsSubPathOf(string candidate, string root)
    {
        var rootWithSeparator = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidateWithSeparator = candidate.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return candidateWithSeparator.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
    }

    private static string SanitizeFilePart(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        var chars = value.Trim().ToLowerInvariant()
            .Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '-')
            .ToArray();
        var result = new string(chars).Trim('-', '.');
        return result.Length == 0 ? fallback : result;
    }
}
