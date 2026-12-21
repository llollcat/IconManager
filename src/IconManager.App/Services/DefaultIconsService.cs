using System.Text;
using System.Text.Json;
using IconManager.BundledIcons;
using IconManager.Core.Models;
using IconManager.Core.Rendering;
using IconManager.Core.Services;

namespace IconManager.App.Services;

/// <summary>
/// Материализует встроенный набор иконок в папку библиотеки default\\:
/// default\\&lt;slug&gt;.ico (многоразмерные) и default\\index.json с названиями, цветами и ключевыми словами.
/// После этого встроенные иконки ничем не отличаются от остальных файлов библиотеки и индексируются рекурсивно.
/// </summary>
public static class DefaultIconsService
{
    /// <summary>Создаёт отсутствующие файлы иконок по умолчанию и обновляет манифест. Возвращает число созданных .ico.</summary>
    public static async Task<int> EnsureInstalledAsync(LibraryService library, Logger? logger = null, CancellationToken cancellationToken = default)
    {
        library.EnsureCreated();
        var defaultDir = library.DefaultDirectory;
        Directory.CreateDirectory(defaultDir);

        var icons = BundledIconsCatalog.Icons;
        var records = new List<DefaultIconRecord>(icons.Count);
        foreach (var icon in icons)
        {
            records.Add(new DefaultIconRecord
            {
                Slug = icon.Slug,
                Title = icon.Title,
                Hex = ColorHex.Normalize(icon.Hex),
                Keywords = icon.Keywords.ToList(),
            });
        }

        var created = 0;
        var errors = 0;
        var gate = new object();

        await Parallel.ForEachAsync(
            icons,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(2, Math.Min(4, Environment.ProcessorCount)),
                CancellationToken = cancellationToken,
            },
            (icon, ct) =>
            {
                var target = Path.Combine(defaultDir, $"{icon.Slug}.ico");
                if (File.Exists(target) && new FileInfo(target).Length > 0)
                {
                    return ValueTask.CompletedTask;
                }

                try
                {
                    ct.ThrowIfCancellationRequested();
                    var svg = BundledIconsCatalog.GetSvg(icon.Slug);
                    if (string.IsNullOrWhiteSpace(svg))
                    {
                        lock (gate)
                        {
                            errors++;
                        }

                        return ValueTask.CompletedTask;
                    }

                    var ico = SvgIconRenderer.RenderIco(svg, IconStyle.Tile, ColorHex.Normalize(icon.Hex));
                    var temp = target + ".tmp";
                    File.WriteAllBytes(temp, ico);
                    File.Move(temp, target, overwrite: true);
                    lock (gate)
                    {
                        created++;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    lock (gate)
                    {
                        errors++;
                    }

                    logger?.Warn($"Не удалось создать иконку по умолчанию {icon.Slug}.ico: {ex.Message}");
                }

                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);

        // Стабильный порядок манифеста — по slug.
        records.Sort((a, b) => string.Compare(a.Slug, b.Slug, StringComparison.OrdinalIgnoreCase));
        try
        {
            var manifestPath = library.DefaultManifestPath;
            var json = JsonSerializer.Serialize(records, JsonDefaults.Options);
            var temp = manifestPath + ".tmp";
            await File.WriteAllTextAsync(temp, json, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            File.Move(temp, manifestPath, overwrite: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger?.Warn($"Не удалось записать манифест иконок по умолчанию: {ex.Message}");
        }

        if (created > 0 || errors > 0)
        {
            logger?.Info($"Иконки по умолчанию в «{defaultDir}»: создано {created}, ошибок {errors}, всего {icons.Count}.");
        }

        return created;
    }
}
