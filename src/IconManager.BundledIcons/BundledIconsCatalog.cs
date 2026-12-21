using System.Reflection;
using System.Text;
using System.Text.Json;
using IconManager.Core.Models;
using IconManager.Core.Services;

namespace IconManager.BundledIcons;

/// <summary>Описание встроенной иконки в bundled-icons.json.</summary>
internal sealed class BundledIconRecord
{
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Hex { get; set; } = "3B82F6";
    public List<string> Keywords { get; set; } = new();
}

/// <summary>
/// Встроенный набор общих иконок (Lucide, лицензия ISC).
/// SVG и метаданные включены в сборку как embedded-ресурсы — набор доступен офлайн сразу после установки.
/// </summary>
public static class BundledIconsCatalog
{
    private const string ResourcePrefix = "IconManager.BundledIcons.Assets.";
    private static readonly Lazy<IReadOnlyList<CatalogIcon>> LazyIcons = new(LoadIcons);
    private static readonly Assembly Assembly = typeof(BundledIconsCatalog).Assembly;

    /// <summary>Все встроенные иконки.</summary>
    public static IReadOnlyList<CatalogIcon> Icons => LazyIcons.Value;

    private static IReadOnlyList<CatalogIcon> LoadIcons()
    {
        using var stream = Assembly.GetManifestResourceStream("IconManager.BundledIcons.bundled-icons.json");
        if (stream is null)
        {
            return Array.Empty<CatalogIcon>();
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var json = reader.ReadToEnd();
        var records = JsonSerializer.Deserialize<List<BundledIconRecord>>(json, JsonDefaults.Options) ?? new List<BundledIconRecord>();

        var result = new List<CatalogIcon>(records.Count);
        foreach (var record in records)
        {
            if (string.IsNullOrWhiteSpace(record.Slug) || string.IsNullOrWhiteSpace(record.Title))
            {
                continue;
            }

            if (Assembly.GetManifestResourceInfo(ResourcePrefix + record.Slug + ".svg") is null)
            {
                continue;
            }

            result.Add(new CatalogIcon
            {
                Source = IconSources.Bundled,
                Slug = record.Slug,
                Title = record.Title,
                Hex = ColorHex.Normalize(record.Hex),
                SourceUrl = null,
                Keywords = record.Keywords.ToArray(),
            });
        }

        return result;
    }

    /// <summary>Возвращает оригинальный SVG встроенной иконки по slug или null, если такой нет.</summary>
    public static string? GetSvg(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        var normalized = slug.Trim().ToLowerInvariant();
        using var stream = Assembly.GetManifestResourceStream(ResourcePrefix + normalized + ".svg");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static bool Contains(string slug) =>
        !string.IsNullOrWhiteSpace(slug) &&
        Assembly.GetManifestResourceInfo(ResourcePrefix + slug.Trim().ToLowerInvariant() + ".svg") is not null;
}
