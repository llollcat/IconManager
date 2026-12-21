using IconManager.Core.Models;

namespace IconManager.Core.Services;

/// <summary>
/// Локальный поиск по каталогу иконок (встроенные + Simple Icons).
/// Учитывает slug, название и ключевые слова/алиасы; поддерживает опечатки (Левенштейн).
/// </summary>
public sealed class CatalogSearchIndex
{
    private sealed class Entry
    {
        public required CatalogIcon Icon { get; init; }
        public required string Slug { get; init; }
        public required string TitleNorm { get; init; }
        public required string TitleCompact { get; init; }
        public required string[] TitleTokens { get; init; }
        public required string[] KeywordNorms { get; init; }
        public required int SourcePriority { get; init; }
    }

    private readonly List<Entry> _entries = new();
    private readonly List<CatalogIcon> _icons = new();

    public int Count => _icons.Count;

    public CatalogSearchIndex(IEnumerable<CatalogIcon> icons)
    {
        foreach (var icon in icons)
        {
            var titleTokens = NameNormalizer.Tokenize(icon.Title).Select(t => t.Normalized).Where(t => t.Length > 0).ToArray();
            var titleNorm = string.Join(' ', titleTokens);
            var titleCompact = string.Concat(titleTokens);
            var slug = NameNormalizer.NormalizeWord(icon.Slug);
            if (slug.Length == 0)
            {
                slug = icon.Slug.ToLowerInvariant();
            }

            var keywordNorms = icon.Keywords
                .Select(NameNormalizer.Normalize)
                .Where(k => k.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            _entries.Add(new Entry
            {
                Icon = icon,
                Slug = slug,
                TitleNorm = titleNorm,
                TitleCompact = titleCompact,
                TitleTokens = titleTokens,
                KeywordNorms = keywordNorms,
                SourcePriority = string.Equals(icon.Source, IconSources.Bundled, StringComparison.OrdinalIgnoreCase) ? 1 : 0,
            });
            _icons.Add(icon);
        }
    }

    public IReadOnlyList<CatalogIcon> Icons => _icons;

    /// <summary>Ищет иконки по запросу. Пустой запрос возвращает пустой список.</summary>
    public IReadOnlyList<CatalogIcon> Search(string? query, int limit = 120)
    {
        var queryTokens = NameNormalizer.Tokenize(query)
            .Select(t => t.Normalized)
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (queryTokens.Length == 0 || limit <= 0)
        {
            return Array.Empty<CatalogIcon>();
        }

        var queryCompact = string.Concat(queryTokens);
        var scored = new List<(Entry Entry, double Score)>();

        foreach (var entry in _entries)
        {
            double total = 0;
            var allMatched = true;
            foreach (var token in queryTokens)
            {
                var score = ScoreToken(entry, token);
                if (score <= 0)
                {
                    allMatched = false;
                    break;
                }

                total += score;
            }

            if (!allMatched)
            {
                continue;
            }

            var average = total / queryTokens.Length;

            // Бонусы за совпадение всей строки запроса
            if (string.Equals(entry.Slug, queryCompact, StringComparison.Ordinal) || string.Equals(entry.TitleCompact, queryCompact, StringComparison.Ordinal))
            {
                average += 30;
            }
            else if (entry.TitleCompact.StartsWith(queryCompact, StringComparison.Ordinal) || entry.Slug.StartsWith(queryCompact, StringComparison.Ordinal))
            {
                average += 12;
            }

            scored.Add((entry, average));
        }

        return scored
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Entry.Icon.Title.Length)
            .ThenByDescending(s => s.Entry.SourcePriority)
            .ThenBy(s => s.Entry.Icon.Title, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(s => s.Entry.Icon)
            .ToList();
    }

    private static double ScoreToken(Entry entry, string token)
    {
        var best = 0.0;

        if (entry.Slug == token)
        {
            return 100;
        }

        if (entry.TitleNorm == token)
        {
            return 96;
        }

        if (entry.TitleTokens.Contains(token, StringComparer.Ordinal))
        {
            best = Math.Max(best, 88);
        }

        foreach (var keyword in entry.KeywordNorms)
        {
            if (keyword == token)
            {
                best = Math.Max(best, 60);
                break;
            }
        }

        if (token.Length >= 2)
        {
            if (entry.Slug.StartsWith(token, StringComparison.Ordinal))
            {
                best = Math.Max(best, 72);
            }
            else if (entry.Slug.Contains(token, StringComparison.Ordinal))
            {
                best = Math.Max(best, 46);
            }

            if (entry.TitleCompact.StartsWith(token, StringComparison.Ordinal))
            {
                best = Math.Max(best, 62);
            }
            else if (entry.TitleNorm.Contains(token, StringComparison.Ordinal))
            {
                best = Math.Max(best, 42);
            }

            if (best < 42)
            {
                foreach (var keyword in entry.KeywordNorms)
                {
                    if (keyword.Contains(token, StringComparison.Ordinal))
                    {
                        best = Math.Max(best, 30);
                        break;
                    }
                }
            }
        }

        if (token.Length >= 4 && best < 60)
        {
            // Нечёткое сравнение с токенами названия и slug (опечатки)
            var fuzzy = 0.0;
            foreach (var titleToken in entry.TitleTokens)
            {
                if (Math.Abs(titleToken.Length - token.Length) <= 2)
                {
                    fuzzy = Math.Max(fuzzy, NameNormalizer.Similarity(token, titleToken));
                }
            }

            if (Math.Abs(entry.Slug.Length - token.Length) <= 2)
            {
                fuzzy = Math.Max(fuzzy, NameNormalizer.Similarity(token, entry.Slug));
            }

            if (fuzzy >= 0.75)
            {
                best = Math.Max(best, 40 * fuzzy);
            }
        }

        return best;
    }
}
