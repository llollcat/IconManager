using System.Text.Json;
using IconManager.Core.Models;
using IconManager.Core.Services;

namespace IconManager.SimpleIcons;

/// <summary>
/// Разбор JSON-индекса Simple Icons (файл data/simple-icons.json из npm-пакета simple-icons).
/// Slug берётся из поля slug (в новых версиях оно есть у всех записей) или вычисляется по правилам SDK (titleToSlug).
/// </summary>
public static class SimpleIconsIndexParser
{
    /// <summary>
    /// Версия npm-пакета simple-icons. Индекс и запасные источники SVG привязаны к одной версии:
    /// CDN может отдавать разные версии для разных файлов.
    /// При обновлении набора достаточно поменять версию здесь.
    /// </summary>
    public const string PackageVersion = "16.41.0";

    /// <summary>
    /// Источники индекса в порядке предпочтения. jsDelivr — быстрый CDN, но в некоторых сетях
    /// его DNS не резолвится, поэтому есть резервные зеркала (GitHub raw, unpkg, npm-пакет).
    /// </summary>
    public static IReadOnlyList<string> IndexUrls { get; } =
    [
        "https://cdn.jsdelivr.net/npm/simple-icons@" + PackageVersion + "/data/simple-icons.json",
        "https://raw.githubusercontent.com/simple-icons/simple-icons/" + PackageVersion + "/data/simple-icons.json",
        "https://unpkg.com/simple-icons@" + PackageVersion + "/data/simple-icons.json",
    ];

    /// <summary>Первый (основной) источник индекса.</summary>
    public const string IndexUrl = "https://cdn.jsdelivr.net/npm/simple-icons@" + PackageVersion + "/data/simple-icons.json";

    /// <summary>npm-пакет целиком — последний резерв, если зеркала недоступны.</summary>
    public const string TarballUrl = "https://registry.npmjs.org/simple-icons/-/simple-icons-" + PackageVersion + ".tgz";

    /// <summary>Шаблоны URL SVG в порядке предпочтения: {0} — slug, {1} — цвет.</summary>
    public static IReadOnlyList<string> SvgUrlTemplates { get; } =
    [
        "https://cdn.simpleicons.org/{0}/{1}",
        "https://cdn.jsdelivr.net/npm/simple-icons@" + PackageVersion + "/icons/{0}.svg",
        "https://raw.githubusercontent.com/simple-icons/simple-icons/" + PackageVersion + "/icons/{0}.svg",
        "https://unpkg.com/simple-icons@" + PackageVersion + "/icons/{0}.svg",
    ];

    /// <summary>Основной источник SVG: CDN simpleicons.org с окраской в цвет бренда.</summary>
    public const string CdnSvgUrlTemplate = "https://cdn.simpleicons.org/{0}/{1}";

    /// <summary>Запасной источник SVG из npm-пакета (jsDelivr).</summary>
    public const string PackageSvgUrlTemplate = "https://cdn.jsdelivr.net/npm/simple-icons@" + PackageVersion + "/icons/{0}.svg";

    private static readonly (string From, string To)[] SlugReplacements =
    [
        ("+", "plus"),
        (".", "dot"),
        ("&", "and"),
        ("đ", "d"),
        ("ħ", "h"),
        ("ı", "i"),
        ("ĸ", "k"),
        ("ŀ", "l"),
        ("ł", "l"),
        ("ß", "ss"),
        ("ŧ", "t"),
        ("ø", "o"),
    ];

    /// <summary>Преобразует название иконки в slug по правилам Simple Icons.</summary>
    public static string TitleToSlug(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var slug = title.Trim().ToLowerInvariant();
        foreach (var (from, to) in SlugReplacements)
        {
            slug = slug.Replace(from, to, StringComparison.Ordinal);
        }

        var decomposed = slug.Normalize(System.Text.NormalizationForm.FormD);
        var builder = new System.Text.StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>Разбирает JSON-индекс в список иконок каталога. Некорректные записи пропускаются.</summary>
    public static IReadOnlyList<CatalogIcon> Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Пустой индекс Simple Icons.");
        }

        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Индекс Simple Icons должен быть массивом.");
        }

        var result = new List<CatalogIcon>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var title = GetString(element, "title");
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var explicitSlug = GetString(element, "slug");
            var slug = !string.IsNullOrWhiteSpace(explicitSlug) ? explicitSlug.Trim().ToLowerInvariant() : TitleToSlug(title);
            if (slug.Length == 0 || !seen.Add(slug))
            {
                continue;
            }

            var hex = ColorHex.Normalize(GetString(element, "hex"));
            var source = GetString(element, "source");

            var keywords = new List<string>();
            if (element.TryGetProperty("aliases", out var aliases) && aliases.ValueKind == JsonValueKind.Object)
            {
                foreach (var key in new[] { "aka", "dupe" })
                {
                    if (!aliases.TryGetProperty(key, out var list) || list.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    foreach (var item in list.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            var alias = item.GetString();
                            if (!string.IsNullOrWhiteSpace(alias))
                            {
                                keywords.Add(alias.Trim());
                            }
                        }
                    }
                }
            }

            result.Add(new CatalogIcon
            {
                Source = IconSources.SimpleIcons,
                Slug = slug,
                Title = title.Trim(),
                Hex = hex,
                SourceUrl = string.IsNullOrWhiteSpace(source) ? null : source.Trim(),
                Keywords = keywords,
            });
        }

        result.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private static string? GetString(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var value))
        {
            if (value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }

            if (value.ValueKind == JsonValueKind.Number)
            {
                return value.GetRawText();
            }
        }

        return null;
    }
}
