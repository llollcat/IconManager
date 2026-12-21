using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using IconManager.Core.Models;
using IconManager.Core.Services;

namespace IconManager.SimpleIcons;

/// <summary>
/// Провайдер Simple Icons: синхронизация индекса с локальным кэшем, загрузка SVG с кэшированием.
/// Источники перебираются по очереди (jsDelivr → GitHub raw → unpkg → npm-пакет), поэтому
/// недоступность одного CDN не ломает поиск. После синхронизации поиск работает офлайн.
/// </summary>
public sealed class SimpleIconsProvider : IDisposable
{
    private static readonly TimeSpan IndexTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan TarballTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan SvgTimeout = TimeSpan.FromSeconds(20);

    private readonly AppPaths _paths;
    private readonly Logger? _logger;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private IReadOnlyList<CatalogIcon> _icons = Array.Empty<CatalogIcon>();

    public SimpleIconsProvider(AppPaths paths, Logger? logger = null, HttpClient? httpClient = null)
    {
        _paths = paths;
        _logger = logger;
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? CreateDefaultHttpClient();
    }

    public IReadOnlyList<CatalogIcon> Icons => _icons;

    public bool HasIndex => _icons.Count > 0;

    /// <summary>Источник, из которого был успешно загружен последний индекс (для интерфейса).</summary>
    public string? LastIndexSource { get; private set; }

    /// <summary>Подробности последней ошибки синхронизации (null, если всё в порядке).</summary>
    public string? LastSyncError { get; private set; }

    private static HttpClient CreateDefaultHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("IconManager", "1.0"));
        return client;
    }

    /// <summary>Загружает индекс из локального кэша. Возвращает количество иконок (0, если кэша нет).</summary>
    public int LoadFromCache()
    {
        try
        {
            var cacheFile = _paths.SimpleIconsIndexCacheFile;
            if (!File.Exists(cacheFile))
            {
                _icons = Array.Empty<CatalogIcon>();
                return 0;
            }

            var json = File.ReadAllText(cacheFile, Encoding.UTF8);
            _icons = SimpleIconsIndexParser.Parse(json);
            _logger?.Info($"Индекс Simple Icons загружен из кэша: {_icons.Count} иконок.");
            return _icons.Count;
        }
        catch (Exception ex)
        {
            _logger?.Error("Не удалось прочитать кэш индекса Simple Icons", ex);
            _icons = Array.Empty<CatalogIcon>();
            return 0;
        }
    }

    /// <summary>Скачивает свежий индекс Simple Icons (с резервными источниками), сохраняет его в кэш и делает активным.</summary>
    public async Task<int> SyncIndexAsync(CancellationToken cancellationToken = default)
    {
        _logger?.Info("Синхронизация индекса Simple Icons…");
        var errors = new List<string>();
        Exception? lastException = null;

        foreach (var url in SimpleIconsIndexParser.IndexUrls)
        {
            var sourceName = GetSourceName(url);
            try
            {
                var json = await DownloadStringAsync(url, IndexTimeout, cancellationToken).ConfigureAwait(false);
                return await ApplyIndexAsync(json, sourceName, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastException = ex;
                errors.Add($"{sourceName}: {ex.Message}");
                _logger?.Warn($"Источник индекса {sourceName} недоступен: {ex.Message}");
            }
        }

        // Последний резерв — весь npm-пакет (tar.gz), внутри есть data/simple-icons.json.
        try
        {
            var bytes = await DownloadBytesAsync(SimpleIconsIndexParser.TarballUrl, TarballTimeout, cancellationToken).ConfigureAwait(false);
            var json = ExtractTarGzEntry(bytes, "package/data/simple-icons.json")
                ?? throw new InvalidDataException("В npm-пакете нет data/simple-icons.json.");
            return await ApplyIndexAsync(json, "npm-пакет", cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            lastException = ex;
            errors.Add($"npm-пакет: {ex.Message}");
            _logger?.Warn($"Не удалось получить индекс Simple Icons из npm-пакета: {ex.Message}");
        }

        LastSyncError = string.Join(Environment.NewLine, errors);
        _logger?.Warn("Индекс Simple Icons не обновлён ни из одного источника.");
        throw new HttpRequestException(
            "Не удалось загрузить индекс Simple Icons ни из одного источника:" + Environment.NewLine + LastSyncError,
            lastException);
    }

    private async Task<int> ApplyIndexAsync(string json, string sourceName, CancellationToken cancellationToken)
    {
        var icons = await Task.Run(() => SimpleIconsIndexParser.Parse(json), cancellationToken).ConfigureAwait(false);
        if (icons.Count == 0)
        {
            throw new InvalidDataException("Индекс Simple Icons не содержит иконок.");
        }

        try
        {
            Directory.CreateDirectory(_paths.CacheDirectory);
            var cacheFile = _paths.SimpleIconsIndexCacheFile;
            var temp = cacheFile + ".tmp";
            await File.WriteAllTextAsync(temp, json, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            File.Move(temp, cacheFile, overwrite: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Кэш не критичен для текущего сеанса — индекс уже получен.
            _logger?.Error("Не удалось сохранить кэш индекса Simple Icons", ex);
        }

        _icons = icons;
        LastIndexSource = sourceName;
        LastSyncError = null;
        _logger?.Info($"Индекс Simple Icons обновлён: {icons.Count} иконок (источник: {sourceName}).");
        return icons.Count;
    }

    /// <summary>
    /// Возвращает SVG иконки Simple Icons: из локального кэша, а при отсутствии — скачивает
    /// с первого доступного источника (simpleicons.org → jsDelivr → GitHub raw → unpkg) и кэширует.
    /// </summary>
    public async Task<string> GetSvgAsync(CatalogIcon icon, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(icon.Source, IconSources.SimpleIcons, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Иконка не относится к Simple Icons.", nameof(icon));
        }

        var cacheFile = GetSvgCachePath(icon.Slug);
        if (File.Exists(cacheFile))
        {
            try
            {
                var cached = await File.ReadAllTextAsync(cacheFile, cancellationToken).ConfigureAwait(false);
                if (cached.Contains("<svg", StringComparison.OrdinalIgnoreCase))
                {
                    return cached;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.Warn($"Не удалось прочитать кэш SVG {icon.Slug}: {ex.Message}");
            }
        }

        var slug = Uri.EscapeDataString(icon.Slug);
        var hex = ColorHex.Normalize(icon.Hex);
        var errors = new List<string>();

        foreach (var template in SimpleIconsIndexParser.SvgUrlTemplates)
        {
            var url = string.Format(template, slug, hex);
            var svg = await TryDownloadSvgAsync(url, icon.Slug, errors, cancellationToken).ConfigureAwait(false);
            if (svg is null)
            {
                continue;
            }

            try
            {
                Directory.CreateDirectory(_paths.SimpleIconsSvgCacheDirectory);
                var temp = cacheFile + ".tmp";
                await File.WriteAllTextAsync(temp, svg, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
                File.Move(temp, cacheFile, overwrite: true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.Warn($"Не удалось сохранить SVG {icon.Slug} в кэш: {ex.Message}");
            }

            return svg;
        }

        throw new HttpRequestException(
            $"Не удалось скачать SVG иконки «{icon.Slug}» ни из одного источника:" + Environment.NewLine + string.Join(Environment.NewLine, errors));
    }

    public string GetSvgCachePath(string slug) =>
        Path.Combine(_paths.SimpleIconsSvgCacheDirectory, $"{slug}.svg");

    private async Task<string?> TryDownloadSvgAsync(string url, string slug, List<string> errors, CancellationToken cancellationToken)
    {
        try
        {
            var svg = await DownloadStringAsync(url, SvgTimeout, cancellationToken).ConfigureAwait(false);
            if (!svg.Contains("<svg", StringComparison.OrdinalIgnoreCase))
            {
                var message = "источник вернул не SVG";
                errors.Add($"{GetSourceName(url)}: {message}");
                _logger?.Warn($"Источник SVG {url} вернул некорректный SVG для «{slug}».");
                return null;
            }

            return svg;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            errors.Add($"{GetSourceName(url)}: {ex.Message}");
            _logger?.Warn($"Не удалось скачать SVG {url} для «{slug}»: {ex.Message}");
            return null;
        }
    }

    private async Task<string> DownloadStringAsync(string url, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        using var response = await _httpClient.GetAsync(url, timeoutCts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
    }

    private async Task<byte[]> DownloadBytesAsync(string url, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(timeoutCts.Token).ConfigureAwait(false);
    }

    private static string? ExtractTarGzEntry(byte[] tarball, string entryName)
    {
        using var gzip = new GZipStream(new MemoryStream(tarball), CompressionMode.Decompress);
        using var tar = new TarReader(gzip);
        while (tar.GetNextEntry() is { } entry)
        {
            if (!string.Equals(entry.Name, entryName, StringComparison.OrdinalIgnoreCase) || entry.DataStream is null)
            {
                continue;
            }

            using var reader = new StreamReader(entry.DataStream, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        return null;
    }

    private static string GetSourceName(string url)
    {
        if (url.Contains("cdn.jsdelivr.net", StringComparison.OrdinalIgnoreCase))
        {
            return "jsDelivr";
        }

        if (url.Contains("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
        {
            return "GitHub raw";
        }

        if (url.Contains("unpkg.com", StringComparison.OrdinalIgnoreCase))
        {
            return "unpkg";
        }

        if (url.Contains("simpleicons.org", StringComparison.OrdinalIgnoreCase))
        {
            return "simpleicons.org";
        }

        if (url.Contains("registry.npmjs.org", StringComparison.OrdinalIgnoreCase))
        {
            return "npm-пакет";
        }

        return url;
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
