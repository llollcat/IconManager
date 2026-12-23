using System.Text;
using IconManager.App.Models;
using IconManager.BundledIcons;
using IconManager.Core.Models;
using IconManager.Core.Rendering;
using IconManager.Core.Services;
using IconManager.SimpleIcons;
using IconManager.Windows;
using Microsoft.UI.Xaml.Media.Imaging;

namespace IconManager.App.Services;

/// <summary>
/// Единый каталог иконок: все файлы библиотеки (включая default и пользовательские подпапки),
/// встроенный набор и Simple Icons — одним списком, без деления на типы.
/// Отвечает за поиск, предпросмотр, импорт своих иконок/иконок из EXE и подготовку .ico к применению.
/// </summary>
public sealed class CatalogService
{
    private static readonly string[] FeaturedBrandSlugs =
    [
        "github", "telegram", "youtube", "figma", "steam", "discord", "spotify", "vk",
        "instagram", "whatsapp", "gitlab", "docker", "notion", "obsidian", "python", "google",
        "gmail", "googledrive", "android", "apple", "linux", "jetbrains", "blender", "unity",
        "unrealengine", "trello", "jira", "slack", "zoom", "netflix",
    ];

    private readonly SimpleIconsProvider _provider;
    private readonly LibraryService _library;
    private readonly SettingsService _settings;
    private readonly Logger _logger;
    private readonly object _catalogLock = new();
    private readonly object _previewLock = new();
    private readonly Dictionary<string, BitmapImage> _previewCache = new(StringComparer.Ordinal);

    private readonly IReadOnlyList<CatalogIcon> _bundled;
    private IReadOnlyList<CatalogIcon> _simpleIcons = Array.Empty<CatalogIcon>();
    private IReadOnlyList<LibraryIcon> _libraryIcons = Array.Empty<LibraryIcon>();
    private IReadOnlyList<CatalogIcon> _libraryCatalogIcons = Array.Empty<CatalogIcon>();
    private IReadOnlyList<CatalogIcon> _allIcons = Array.Empty<CatalogIcon>();
    private IReadOnlyDictionary<string, CatalogIcon> _simpleBySlug =
        new Dictionary<string, CatalogIcon>(StringComparer.OrdinalIgnoreCase);
    private CatalogSearchIndex _searchIndex = new(Array.Empty<CatalogIcon>());

    public event Action? CatalogChanged;

    public CatalogService(SimpleIconsProvider provider, LibraryService library, SettingsService settings, Logger logger)
    {
        _provider = provider;
        _library = library;
        _settings = settings;
        _logger = logger;
        _bundled = BundledIconsCatalog.Icons;
        RebuildUnifiedCore();
    }

    /// <summary>Встроенный набор (исходные SVG-иконки Lucide).</summary>
    public IReadOnlyList<CatalogIcon> BundledIcons => _bundled;

    /// <summary>Иконки индекса Simple Icons.</summary>
    public IReadOnlyList<CatalogIcon> SimpleIconsIcons => _simpleIcons;

    /// <summary>Все иконки единого каталога: библиотека + встроенный набор + Simple Icons.</summary>
    public IReadOnlyList<CatalogIcon> AllIcons => _allIcons;

    /// <summary>Проиндексированные файлы библиотеки (включая default и пользовательские подпапки).</summary>
    public IReadOnlyList<LibraryIcon> LibraryIcons => _libraryIcons;

    public bool HasSimpleIcons => _simpleIcons.Count > 0;

    public int TotalCount => _allIcons.Count;

    public int LibraryCount => _libraryIcons.Count;

    public string? LastSyncError => _provider.LastSyncError;

    public string? LastSyncSource => _provider.LastIndexSource;

    /// <summary>Иконка является локальным файлом (своя иконка, EXE или файл библиотеки), а не SVG каталога.</summary>
    public static bool IsNativeIcon(CatalogIcon icon) =>
        string.Equals(icon.Source, IconSources.OwnFile, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(icon.Source, IconSources.Executable, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(icon.Source, IconSources.LibraryFile, StringComparison.OrdinalIgnoreCase);

    private static bool IsExecutableFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var ext = Path.GetExtension(path);
        return string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ext, ".dll", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Загружает индекс Simple Icons из локального кэша и индексирует библиотеку (синхронно, при старте).</summary>
    public void InitializeFromCache()
    {
        try
        {
            var count = _provider.LoadFromCache();
            if (count > 0)
            {
                _simpleIcons = _provider.Icons;
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Не удалось инициализировать каталог из кэша", ex);
        }

        lock (_catalogLock)
        {
            RebuildUnifiedCore();
        }
    }

    /// <summary>Перечитывает все .ico библиотеки (рекурсивно, включая default и пользовательские папки) и перестраивает каталог.</summary>
    public void ReloadLibrary()
    {
        ReloadLibraryCore(raiseEvent: true);
    }

    private void ReloadLibraryCore(bool raiseEvent)
    {
        try
        {
            IReadOnlyList<LibraryIcon> indexed;
            IReadOnlyList<CatalogIcon> libraryCatalog;
            lock (_catalogLock)
            {
                indexed = _library.IndexIcons();
                var list = new List<CatalogIcon>(indexed.Count);
                foreach (var libraryIcon in indexed)
                {
                    list.Add(libraryIcon.ToCatalogIcon());
                }

                _libraryIcons = indexed;
                _libraryCatalogIcons = list;
                libraryCatalog = list;
                RebuildUnifiedCore();
            }

            if (raiseEvent)
            {
                _logger.Info($"Каталог обновлён: иконок библиотеки {indexed.Count}, всего {_allIcons.Count}.");
                CatalogChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Не удалось перестроить каталог иконок", ex);
        }
    }

    /// <summary>Собирает единый список без дублей по ключу: библиотека → встроенные → Simple Icons.</summary>
    private void RebuildUnifiedCore()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unified = new List<CatalogIcon>(_libraryCatalogIcons.Count + _bundled.Count + _simpleIcons.Count);
        void AddUnique(IEnumerable<CatalogIcon> icons)
        {
            foreach (var icon in icons)
            {
                if (seen.Add(icon.Key))
                {
                    unified.Add(icon);
                }
            }
        }

        AddUnique(_libraryCatalogIcons);
        AddUnique(_bundled);
        AddUnique(_simpleIcons);

        _allIcons = unified;
        _searchIndex = new CatalogSearchIndex(unified);

        var bySlug = new Dictionary<string, CatalogIcon>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in _simpleIcons)
        {
            bySlug.TryAdd(icon.Slug, icon);
        }

        _simpleBySlug = bySlug;

        lock (_previewLock)
        {
            _previewCache.Clear();
        }
    }

    /// <summary>Скачивает свежий индекс Simple Icons (с резервными источниками) и перестраивает каталог.</summary>
    public async Task<int> SyncSimpleIconsAsync(CancellationToken cancellationToken = default)
    {
        var count = await _provider.SyncIndexAsync(cancellationToken);
        if (count > 0)
        {
            _simpleIcons = _provider.Icons;
            ReloadLibraryCore(raiseEvent: true);
            try
            {
                _settings.Update(s => s.SimpleIconsIndexSyncedAt = DateTimeOffset.Now);
            }
            catch (Exception ex)
            {
                _logger.Warn($"Не удалось сохранить дату синхронизации индекса: {ex.Message}");
            }
        }

        return count;
    }

    /// <summary>Поиск по единому каталогу (slug, название, ключевые слова, опечатки).</summary>
    public IReadOnlyList<CatalogIcon> Search(string? query, int limit = 120) => _searchIndex.Search(query, limit);

    /// <summary>
    /// Иконки для пустого запроса: все локальные иконки библиотеки (default, свои, из EXE, пользовательские папки),
    /// затем встроенные и популярные бренды Simple Icons. Всё одним списком.
    /// </summary>
    public IReadOnlyList<CatalogIcon> GetFeaturedIcons()
    {
        var result = new List<CatalogIcon>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var icon in _libraryCatalogIcons)
        {
            if (seen.Add(icon.Key))
            {
                result.Add(icon);
            }
        }

        foreach (var icon in _bundled)
        {
            if (seen.Add(icon.Key))
            {
                result.Add(icon);
            }
        }

        var simpleBySlug = _simpleBySlug;
        foreach (var slug in FeaturedBrandSlugs)
        {
            if (simpleBySlug.TryGetValue(slug, out var icon) && seen.Add(icon.Key))
            {
                result.Add(icon);
            }
        }

        return result;
    }

    /// <summary>Возвращает исходный SVG иконки каталога (встроенные — из ресурсов, Simple Icons — из кэша или сети).</summary>
    public async Task<string> GetSvgAsync(CatalogIcon icon, CancellationToken cancellationToken = default)
    {
        if (IsNativeIcon(icon))
        {
            throw new InvalidOperationException("У локальной иконки нет SVG-исходника.");
        }

        if (string.Equals(icon.Source, IconSources.Bundled, StringComparison.OrdinalIgnoreCase))
        {
            return BundledIconsCatalog.GetSvg(icon.Slug)
                ?? throw new InvalidOperationException($"Встроенная иконка «{icon.Slug}» не найдена.");
        }

        return await _provider.GetSvgAsync(icon, cancellationToken);
    }

    /// <summary>Рендерит PNG-предпросмотр иконки (с кэшем в памяти).</summary>
    public async Task<BitmapImage?> GetPreviewImageAsync(CatalogIcon icon, IconStyle style, string colorHex, int size = 96, CancellationToken cancellationToken = default)
    {
        var color = ColorHex.Normalize(colorHex);
        var native = IsNativeIcon(icon);
        var key = native
            ? $"native|{icon.Key}|{icon.FilePath}|{icon.IconIndex}|{size}"
            : $"{icon.Key}|{style}|{color}|{size}";

        lock (_previewLock)
        {
            if (_previewCache.TryGetValue(key, out var cached))
            {
                return cached;
            }
        }

        try
        {
            byte[]? png;
            if (native)
            {
                png = await RenderNativePreviewAsync(icon, cancellationToken).ConfigureAwait(true);
            }
            else if (string.Equals(icon.Source, IconSources.Bundled, StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrWhiteSpace(icon.FilePath) &&
                     !BundledIconsCatalog.Contains(icon.Slug))
            {
                // Запасной путь, если SVG встроенной иконки недоступен, а локальный файл есть.
                png = await RenderNativePreviewAsync(icon, cancellationToken).ConfigureAwait(true);
            }
            else
            {
                var svg = await GetSvgAsync(icon, cancellationToken).ConfigureAwait(true);
                png = await Task.Run(() => SvgIconRenderer.RenderPng(svg, style, color, size), cancellationToken);
            }

            if (png is null)
            {
                return null;
            }

            var bitmap = await BitmapHelper.FromBytesAsync(png);
            if (bitmap is not null)
            {
                lock (_previewLock)
                {
                    if (_previewCache.Count > 900)
                    {
                        _previewCache.Clear();
                    }

                    _previewCache[key] = bitmap;
                }
            }

            return bitmap;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Warn($"Не удалось построить предпросмотр {icon.Key}: {ex.Message}");
            return null;
        }
    }

    private static async Task<byte[]?> RenderNativePreviewAsync(CatalogIcon icon, CancellationToken cancellationToken)
    {
        var path = icon.FilePath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        if (IsExecutableFile(path))
        {
            return await Task.Run(() => ExecutableIconExtractor.ExtractPng(path, icon.IconIndex), cancellationToken);
        }

        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        return await Task.Run(() => RasterIconRenderer.TryGetPreviewPng(bytes), cancellationToken);
    }

    /// <summary>
    /// Загружает предпросмотры для плиток сетки (не более 6 одновременно).
    /// Вызывается из UI-потока: элементы обновляются в UI-контексте.
    /// </summary>
    public async Task LoadTilesAsync(IReadOnlyList<IconTile> tiles, IconStyle style, int size, CancellationToken cancellationToken = default)
    {
        using var gate = new SemaphoreSlim(6);
        var tasks = new List<Task>(tiles.Count);
        foreach (var tile in tiles)
        {
            tasks.Add(LoadTileAsync(tile, style, size, gate, cancellationToken));
        }

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
            // Игнорируем отмену.
        }
    }

    private async Task LoadTileAsync(IconTile tile, IconStyle style, int size, SemaphoreSlim gate, CancellationToken cancellationToken)
    {
        try
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                var image = await GetPreviewImageAsync(tile.Icon, style, tile.PreviewColorHex, size, cancellationToken);
                if (image is not null && !cancellationToken.IsCancellationRequested)
                {
                    tile.Preview = image;
                }
            }
            finally
            {
                gate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // Поиск изменился — старая загрузка отменена.
        }
        catch (Exception ex)
        {
            _logger.Warn($"Ошибка загрузки предпросмотра {tile.Icon.Key}: {ex.Message}");
        }
    }

    /// <summary>
    /// Готовит иконку к применению: локальный .ico используется как есть, иконка из EXE извлекается,
    /// SVG-иконки каталога рендерятся в многоразмерный .ico и сохраняются вариантом в библиотеку.
    /// </summary>
    public async Task<PreparedIcon> PrepareLibraryIconAsync(CatalogIcon icon, IconStyle style, string colorHex, CancellationToken cancellationToken = default)
    {
        var color = ColorHex.Normalize(colorHex);
        var brand = ColorHex.Normalize(icon.Hex);

        // Иконка из EXE/DLL, выбранная, например, подбором по папке: извлекаем и сохраняем в библиотеку.
        if (string.Equals(icon.Source, IconSources.Executable, StringComparison.OrdinalIgnoreCase) &&
            IsExecutableFile(icon.FilePath))
        {
            var executablePath = icon.FilePath!;
            var origin = ExecutableOrigin(executablePath, icon.IconIndex);
            var title = string.IsNullOrWhiteSpace(icon.Title)
                ? Path.GetFileNameWithoutExtension(executablePath)
                : icon.Title;

            // Если такая же иконка из этого файла уже сохранена — переиспользуем её.
            var existingExecutable = _library.LoadEntries().FirstOrDefault(e =>
                string.Equals(e.Source, IconSources.Executable, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Origin, origin, StringComparison.OrdinalIgnoreCase));
            if (existingExecutable is not null)
            {
                var existingPath = _library.ResolveIcoPath(existingExecutable);
                if (File.Exists(existingPath))
                {
                    return new PreparedIcon(existingExecutable, existingPath, ResolveSvgOrNull(existingExecutable), icon, style, color);
                }
            }

            var png = await Task.Run(() => ExecutableIconExtractor.ExtractPng(executablePath, icon.IconIndex), cancellationToken)
                ?? throw new InvalidOperationException($"Не удалось извлечь иконку из «{Path.GetFileName(executablePath)}».");
            var icoBytes = await Task.Run(() => RasterIconRenderer.BuildIco(png), cancellationToken);
            var entry = await Task.Run(
                () => _library.AddCustomIcon(title, IconSources.Executable, icoBytes, origin: origin),
                cancellationToken);
            return new PreparedIcon(entry, _library.ResolveIcoPath(entry), ResolveSvgOrNull(entry), icon, style, color);
        }

        // Локальный файл библиотеки (своя иконка, EXE-иконка из library.json или .ico из пользовательской папки).
        if (IsNativeIcon(icon))
        {
            var path = icon.FilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                throw new FileNotFoundException("Файл иконки не найден.", path);
            }

            if (string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase))
            {
                var libraryIcon = FindLibraryIcon(icon);
                return new PreparedIcon(libraryIcon?.Entry, path, libraryIcon?.SvgPath, icon, style, color);
            }

            // Растровый файл вне .ico — преобразуем и сохраняем в библиотеку.
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            var icoBytes = await Task.Run(() => RasterIconRenderer.BuildIco(bytes), cancellationToken);
            var title = string.IsNullOrWhiteSpace(icon.Title) ? Path.GetFileNameWithoutExtension(path) : icon.Title;
            var entry = await Task.Run(
                () => _library.AddCustomIcon(title, IconSources.OwnFile, icoBytes, origin: path),
                cancellationToken);
            return new PreparedIcon(entry, _library.ResolveIcoPath(entry), null, icon, style, color);
        }

        // Иконка по умолчанию из папки default в исходном виде (плитка, фирменный цвет) — применяем сам файл.
        if (string.Equals(icon.Source, IconSources.Bundled, StringComparison.OrdinalIgnoreCase) &&
            style == IconStyle.Tile &&
            string.Equals(color, brand, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(icon.FilePath) &&
            File.Exists(icon.FilePath) &&
            string.Equals(Path.GetExtension(icon.FilePath), ".ico", StringComparison.OrdinalIgnoreCase))
        {
            var defaultLibraryIcon = FindLibraryIcon(icon);
            return new PreparedIcon(defaultLibraryIcon?.Entry, icon.FilePath!, defaultLibraryIcon?.SvgPath, icon, style, color);
        }

        var existing = _library.FindVariant(icon.Source, icon.Slug, style, color, brand);
        if (existing is not null)
        {
            var existingIco = _library.ResolveIcoPath(existing);
            if (File.Exists(existingIco))
            {
                return new PreparedIcon(existing, existingIco, ResolveSvgOrNull(existing), icon, style, color);
            }
        }

        var svg = await GetSvgAsync(icon, cancellationToken);
        var rendered = await Task.Run(() => SvgIconRenderer.RenderIco(svg, style, color), cancellationToken);
        var savedEntry = await Task.Run(() => _library.AddIcon(icon, style, color, svg, rendered), cancellationToken);
        return new PreparedIcon(savedEntry, _library.ResolveIcoPath(savedEntry), ResolveSvgOrNull(savedEntry), icon, style, color);
    }

    /// <summary>Можно ли удалить эту иконку из библиотеки (файлы по умолчанию защищены).</summary>
    public bool CanRemoveIcon(CatalogIcon icon)
    {
        var libraryIcon = FindLibraryIcon(icon);
        return libraryIcon is not null && !libraryIcon.IsDefault;
    }

    /// <summary>Удаляет локальную иконку из библиотеки и обновляет каталог.</summary>
    public async Task<bool> RemoveIconAsync(CatalogIcon icon, CancellationToken cancellationToken = default)
    {
        var libraryIcon = FindLibraryIcon(icon);
        if (libraryIcon is null || libraryIcon.IsDefault)
        {
            return false;
        }

        var removed = await Task.Run(() => _library.RemoveIcon(libraryIcon), cancellationToken);
        ReloadLibrary();
        return removed;
    }

    /// <summary>Импортирует свой файл иконки (SVG, ICO, PNG, JPG, BMP, WEBP) в библиотеку.</summary>
    public async Task<LibraryEntry> ImportImageFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new FileNotFoundException("Файл иконки не найден.", filePath);
        }

        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        byte[] icoBytes;
        string? svgContent = null;

        if (extension == ".svg")
        {
            svgContent = (await File.ReadAllTextAsync(filePath, Encoding.UTF8, cancellationToken)).TrimStart('\uFEFF');
            if (!svgContent.Contains("<svg", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Файл не является корректным SVG.");
            }

            var svgToRender = svgContent;
            var defaultStyle = DefaultAppearance.ResolveStyle(_settings.Current);
            var defaultColor = DefaultAppearance.ResolveColor(_settings.Current, null);
            icoBytes = await Task.Run(
                () => SvgIconRenderer.RenderIco(svgToRender, defaultStyle, defaultColor),
                cancellationToken);
        }
        else if (extension == ".ico")
        {
            icoBytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
            if (!IcoFile.IsValid(icoBytes) || RasterIconRenderer.TryGetPreviewPng(icoBytes) is null)
            {
                throw new InvalidDataException("Не удалось прочитать файл .ico. Поддерживаются ICO с PNG-изображением (256×256).");
            }
        }
        else
        {
            var imageBytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
            icoBytes = await Task.Run(() => RasterIconRenderer.BuildIco(imageBytes), cancellationToken);
        }

        var title = Path.GetFileNameWithoutExtension(filePath);
        var entry = await Task.Run(
            () => _library.AddCustomIcon(title, IconSources.OwnFile, icoBytes, svgContent, origin: filePath),
            cancellationToken);
        ReloadLibrary();
        return entry;
    }

    /// <summary>Сохраняет выбранную иконку из EXE/DLL в библиотеку.</summary>
    public async Task<LibraryEntry> ImportExecutableIconAsync(
        string executablePath,
        int iconIndex,
        byte[] pngBytes,
        string? title = null,
        CancellationToken cancellationToken = default)
    {
        if (pngBytes is null || pngBytes.Length == 0)
        {
            pngBytes = await Task.Run(() => ExecutableIconExtractor.ExtractPng(executablePath, iconIndex), cancellationToken)
                ?? throw new InvalidOperationException($"Не удалось извлечь иконку из «{Path.GetFileName(executablePath)}».");
        }

        var icoBytes = await Task.Run(() => RasterIconRenderer.BuildIco(pngBytes), cancellationToken);
        var displayTitle = string.IsNullOrWhiteSpace(title)
            ? Path.GetFileNameWithoutExtension(executablePath)
            : title.Trim();
        var origin = ExecutableOrigin(executablePath, iconIndex);
        var entry = await Task.Run(
            () => _library.AddCustomIcon(displayTitle, IconSources.Executable, icoBytes, origin: origin),
            cancellationToken);
        ReloadLibrary();
        return entry;
    }

    /// <summary>Метка источника для иконки из EXE/DLL (файл + индекс иконки).</summary>
    public static string ExecutableOrigin(string executablePath, int iconIndex) =>
        iconIndex == 0 ? executablePath : $"{executablePath}#{iconIndex}";

    /// <summary>Находит иконку единого каталога по ключу избранного ("lib:...", "si:github" и т.п.).</summary>
    public CatalogIcon? FindByFavoriteKey(string? favoriteKey)
    {
        if (string.IsNullOrWhiteSpace(favoriteKey))
        {
            return null;
        }

        return _allIcons.FirstOrDefault(i => string.Equals(i.FavoriteKey, favoriteKey, StringComparison.OrdinalIgnoreCase));
    }

    private LibraryIcon? FindLibraryIcon(CatalogIcon icon)
    {
        if (string.IsNullOrWhiteSpace(icon.FilePath))
        {
            return null;
        }

        foreach (var libraryIcon in _libraryIcons)
        {
            if (string.Equals(libraryIcon.FullPath, icon.FilePath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(libraryIcon.FavoriteKey, icon.FavoriteKey, StringComparison.OrdinalIgnoreCase))
            {
                return libraryIcon;
            }
        }

        return null;
    }

    private string? ResolveSvgOrNull(LibraryEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.SvgFile))
        {
            return null;
        }

        var path = _library.ResolveSvgPath(entry);
        return File.Exists(path) ? path : null;
    }
}
