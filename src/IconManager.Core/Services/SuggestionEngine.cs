using IconManager.Core.Models;

namespace IconManager.Core.Services;

/// <summary>
/// Локальный движок подбора иконок для папки (без нейросетей и без «уверенности» — только явные правила):
/// 1) если в папке есть .exe — берётся иконка из этого файла;
/// 2) иначе по имени папки: синонимы RU/EN, бренд-подсказки, точное совпадение slug/названия/ключевых слов;
/// 3) совпадение по слову и нечёткое сравнение (опечатки);
/// 4) сигналы содержимого папки (расширения файлов, .git) с меньшим весом.
/// Имена папок никуда не отправляются.
/// </summary>
public sealed class SuggestionEngine
{
    private readonly IReadOnlyList<CatalogIcon> _icons;
    private readonly Dictionary<string, CatalogIcon> _byKey;

    private readonly Dictionary<string, List<int>> _slugCompactMap = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _titleNormMap = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _titleCompactMap = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _keywordNormMap = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _keywordCompactMap = new(StringComparer.Ordinal);

    private readonly record struct WordHit(int IconIndex, bool FromKeyword);

    private readonly Dictionary<string, List<WordHit>> _wordHits = new(StringComparer.Ordinal);
    private readonly List<string> _fuzzyWords = new();
    private readonly Dictionary<string, int> _fuzzyWordIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _trigramIndex = new(StringComparer.Ordinal);

    private readonly CatalogIcon? _genericFolderIcon;
    private readonly CatalogIcon? _gitBrandIcon;
    private readonly CatalogIcon? _gitFallbackIcon;

    /// <summary>Иконки, участвующие в подборе (встроенные + индекс Simple Icons).</summary>
    public IReadOnlyList<CatalogIcon> Icons => _icons;

    public SuggestionEngine(IEnumerable<CatalogIcon> catalog)
    {
        _icons = catalog
            .GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        _byKey = new Dictionary<string, CatalogIcon>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in _icons)
        {
            _byKey[icon.Key] = icon;
        }

        for (var index = 0; index < _icons.Count; index++)
        {
            IndexIcon(index, _icons[index]);
        }

        _genericFolderIcon = ResolveIcon(IconSources.Bundled, "folder");
        _gitBrandIcon = ResolveIcon(IconSources.SimpleIcons, "git");
        _gitFallbackIcon = ResolveIcon(IconSources.Bundled, "folder-git-2");
    }

    private void IndexIcon(int index, CatalogIcon icon)
    {
        var slugCompact = NameNormalizer.NormalizeWord(icon.Slug);
        if (slugCompact.Length == 0)
        {
            slugCompact = icon.Slug.ToLowerInvariant();
        }

        AddMap(_slugCompactMap, slugCompact, index);
        AddWord(slugCompact, index, fromKeyword: false);

        var titleTokens = NameNormalizer.Tokenize(icon.Title);
        var titleNorm = string.Join(' ', titleTokens.Select(t => t.Normalized));
        var titleCompact = string.Concat(titleTokens.Select(t => t.Normalized));

        if (titleNorm.Length > 0)
        {
            AddMap(_titleNormMap, titleNorm, index);
            AddMap(_titleCompactMap, titleCompact, index);
            foreach (var token in titleTokens)
            {
                AddWord(token.Normalized, index, fromKeyword: false);
            }
        }

        foreach (var keyword in icon.Keywords)
        {
            var keywordTokens = NameNormalizer.Tokenize(keyword);
            if (keywordTokens.Count == 0)
            {
                continue;
            }

            var keywordNorm = string.Join(' ', keywordTokens.Select(t => t.Normalized));
            var keywordCompact = string.Concat(keywordTokens.Select(t => t.Normalized));
            AddMap(_keywordNormMap, keywordNorm, index);
            AddMap(_keywordCompactMap, keywordCompact, index);

            foreach (var token in keywordTokens)
            {
                AddWord(token.Normalized, index, fromKeyword: true);
            }

            AddWord(keywordCompact, index, fromKeyword: true);
        }
    }

    private static void AddMap(Dictionary<string, List<int>> map, string key, int iconIndex)
    {
        if (key.Length == 0)
        {
            return;
        }

        if (!map.TryGetValue(key, out var list))
        {
            list = new List<int>(1);
            map[key] = list;
        }

        if (!list.Contains(iconIndex))
        {
            list.Add(iconIndex);
        }
    }

    private void AddWord(string word, int iconIndex, bool fromKeyword)
    {
        if (word.Length == 0)
        {
            return;
        }

        if (!_wordHits.TryGetValue(word, out var hits))
        {
            hits = new List<WordHit>(1);
            _wordHits[word] = hits;
        }

        if (!hits.Any(h => h.IconIndex == iconIndex))
        {
            hits.Add(new WordHit(iconIndex, fromKeyword));
        }

        if (word.Length >= 5 && word.All(char.IsAsciiLetterOrDigit))
        {
            if (_fuzzyWordIds.ContainsKey(word))
            {
                return;
            }

            var wordId = _fuzzyWords.Count;
            _fuzzyWords.Add(word);
            _fuzzyWordIds[word] = wordId;
            foreach (var trigram in NameNormalizer.GetTrigrams(word).Distinct(StringComparer.Ordinal))
            {
                if (!_trigramIndex.TryGetValue(trigram, out var ids))
                {
                    ids = new List<int>();
                    _trigramIndex[trigram] = ids;
                }

                ids.Add(wordId);
            }
        }
    }

    private CatalogIcon? ResolveIcon(string source, string slug, string? fallbackSource = null, string? fallbackSlug = null)
    {
        if (_byKey.TryGetValue($"{source}:{slug}", out var icon))
        {
            return icon;
        }

        if (!string.IsNullOrEmpty(fallbackSlug) && _byKey.TryGetValue($"{fallbackSource ?? IconSources.Bundled}:{fallbackSlug}", out var fallback))
        {
            return fallback;
        }

        return null;
    }

    /// <summary>Подбирает иконку по пути папки.</summary>
    public SuggestionResult Suggest(string folderPath, FolderSignals? signals = null)
    {
        var name = GetFolderDisplayName(folderPath);
        return SuggestForName(name, signals);
    }

    public static string GetFolderDisplayName(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return string.Empty;
        }

        var trimmed = folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (trimmed.Length == 0)
        {
            return folderPath;
        }

        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? trimmed : name;
    }

    /// <summary>Подбирает иконку по имени папки (и сигналам содержимого).</summary>
    public SuggestionResult SuggestForName(string folderName, FolderSignals? signals = null)
    {
        // Приоритет: если внутри папки есть исполняемый файл — иконка берётся из него.
        if (signals is not null && signals.HasExecutable)
        {
            var executable = signals.ExecutableFiles[0];
            return new SuggestionResult
            {
                Kind = SuggestionKind.Executable,
                ExecutablePath = executable,
                ExecutableIconIndex = 0,
                Reason = $"иконка из файла «{Path.GetFileName(executable)}»",
            };
        }

        var tokens = NameNormalizer.Tokenize(folderName);
        var candidates = new List<Candidate>();

        if (tokens.Count > 0)
        {
            CollectHintCandidates(tokens, candidates);
            CollectCatalogCandidates(tokens, candidates);
        }

        if (signals is not null)
        {
            CollectExtensionCandidates(signals, candidates);
        }

        var best = candidates
            .OrderByDescending(c => c.Score)
            .ThenByDescending(c => c.Priority)
            .ThenByDescending(c => c.CoveredTokens)
            .ThenBy(c => c.Icon.Slug, StringComparer.Ordinal)
            .ThenBy(c => c.Icon.Source, StringComparer.Ordinal)
            .FirstOrDefault();

        if (best is not null)
        {
            return new SuggestionResult
            {
                Icon = best.Icon,
                Reason = best.Reason,
                Kind = best.Kind,
            };
        }

        if (_genericFolderIcon is not null)
        {
            return new SuggestionResult
            {
                Icon = _genericFolderIcon,
                Reason = "общая иконка папки",
                Kind = SuggestionKind.Generic,
            };
        }

        return SuggestionResult.None;
    }

    private sealed record Candidate(CatalogIcon Icon, double Score, string Reason, SuggestionKind Kind, int Priority, int CoveredTokens);

    private void CollectHintCandidates(IReadOnlyList<NameToken> tokens, List<Candidate> candidates)
    {
        var count = tokens.Count;
        for (var n = Math.Min(3, count); n >= 1; n--)
        {
            for (var start = 0; start + n <= count; start++)
            {
                var phrase = string.Join(' ', tokens.Skip(start).Take(n).Select(t => t.Normalized));
                var originalPhrase = string.Join(' ', tokens.Skip(start).Take(n).Select(t => t.Original));
                var coversAll = n == count;

                if (IconHints.TryGetBrand(phrase, out var alias))
                {
                    var brandIcon = ResolveIcon(IconSources.SimpleIcons, alias.Slug, IconSources.Bundled, alias.FallbackSlug);
                    if (brandIcon is not null)
                    {
                        var resolvedAsBrand = _byKey.ContainsKey($"{IconSources.SimpleIcons}:{alias.Slug}");
                        if (resolvedAsBrand)
                        {
                            candidates.Add(new Candidate(
                                brandIcon,
                                coversAll ? 0.95 : 0.90,
                                $"бренд {brandIcon.Title}",
                                SuggestionKind.BrandHint,
                                Priority: 60,
                                CoveredTokens: n));
                        }
                        else
                        {
                            candidates.Add(new Candidate(
                                brandIcon,
                                coversAll ? 0.86 : 0.82,
                                $"похоже на бренд «{originalPhrase}» → {brandIcon.Title}",
                                SuggestionKind.BrandFallback,
                                Priority: 30,
                                CoveredTokens: n));
                        }
                    }
                }

                if (IconHints.TryGetCategory(phrase, out var bundledSlug))
                {
                    var categoryIcon = ResolveIcon(IconSources.Bundled, bundledSlug);
                    if (categoryIcon is not null)
                    {
                        candidates.Add(new Candidate(
                            categoryIcon,
                            coversAll ? 0.93 : 0.88,
                            $"синоним «{originalPhrase}» → {categoryIcon.Title}",
                            SuggestionKind.CategoryHint,
                            Priority: 50,
                            CoveredTokens: n));
                    }
                }
            }
        }
    }

    private void CollectCatalogCandidates(IReadOnlyList<NameToken> tokens, List<Candidate> candidates)
    {
        var normalizedFull = string.Join(' ', tokens.Select(t => t.Normalized));
        var compactFull = string.Concat(tokens.Select(t => t.Normalized));

        // Точное совпадение slug / названия
        AddExactMap(candidates, _slugCompactMap, compactFull, 0.97, SuggestionKind.ExactMatch, 40, tokens.Count, icon => $"slug совпадает: {icon.Slug}");
        AddExactMap(candidates, _titleNormMap, normalizedFull, 0.96, SuggestionKind.ExactMatch, 40, tokens.Count, icon => $"название совпадает: {icon.Title}");
        if (compactFull != normalizedFull)
        {
            AddExactMap(candidates, _titleCompactMap, compactFull, 0.96, SuggestionKind.ExactMatch, 40, tokens.Count, icon => $"название совпадает: {icon.Title}");
        }

        // Точное совпадение ключевого слова (для встроенных иконок)
        AddKeywordMatch(candidates, _keywordNormMap, normalizedFull, 0.94, tokens.Count);
        if (compactFull != normalizedFull)
        {
            AddKeywordMatch(candidates, _keywordCompactMap, compactFull, 0.94, tokens.Count);
        }

        // Совпадение по слову
        foreach (var token in tokens)
        {
            if (token.Normalized.Length >= 3)
            {
                if (_wordHits.TryGetValue(token.Normalized, out var hits))
                {
                    foreach (var hit in hits)
                    {
                        var icon = _icons[hit.IconIndex];
                        var reason = hit.FromKeyword
                            ? $"ключевое слово «{token.Original}» → {icon.Title}"
                            : $"совпадение по слову «{token.Original}» → {icon.Title}";
                        candidates.Add(new Candidate(icon, 0.90, reason, SuggestionKind.TokenMatch, Priority: 20, CoveredTokens: 1));
                    }
                }
            }
            else if (_slugCompactMap.TryGetValue(token.Normalized, out var slugHits))
            {
                foreach (var index in slugHits)
                {
                    var icon = _icons[index];
                    candidates.Add(new Candidate(icon, 0.90, $"совпадение по слову «{token.Original}» → {icon.Title}", SuggestionKind.TokenMatch, Priority: 20, CoveredTokens: 1));
                }
            }

            // Нечёткое сравнение (опечатки, части слов)
            var fuzzy = FindFuzzyCandidate(token.Normalized, token.Original);
            if (fuzzy is not null)
            {
                candidates.Add(fuzzy);
            }
        }
    }

    private void AddExactMap(
        List<Candidate> candidates,
        Dictionary<string, List<int>> map,
        string key,
        double score,
        SuggestionKind kind,
        int priority,
        int coveredTokens,
        Func<CatalogIcon, string> reasonFactory)
    {
        if (key.Length == 0 || !map.TryGetValue(key, out var list))
        {
            return;
        }

        foreach (var index in list)
        {
            var icon = _icons[index];
            candidates.Add(new Candidate(icon, score, reasonFactory(icon), kind, priority, coveredTokens));
        }
    }

    private void AddKeywordMatch(List<Candidate> candidates, Dictionary<string, List<int>> map, string key, double score, int coveredTokens)
    {
        if (key.Length == 0 || !map.TryGetValue(key, out var list))
        {
            return;
        }

        foreach (var index in list)
        {
            var icon = _icons[index];
            candidates.Add(new Candidate(icon, score, $"ключевое слово: «{icon.Title}»", SuggestionKind.TokenMatch, Priority: 25, coveredTokens));
        }
    }

    private Candidate? FindFuzzyCandidate(string token, string originalToken)
    {
        if (token.Length < 5)
        {
            return null;
        }

        var trigramCounts = new Dictionary<int, int>();
        foreach (var trigram in NameNormalizer.GetTrigrams(token).Distinct(StringComparer.Ordinal))
        {
            if (!_trigramIndex.TryGetValue(trigram, out var wordIds))
            {
                continue;
            }

            foreach (var wordId in wordIds)
            {
                trigramCounts[wordId] = trigramCounts.TryGetValue(wordId, out var count) ? count + 1 : 1;
            }
        }

        if (trigramCounts.Count == 0)
        {
            return null;
        }

        var bestSimilarity = 0.0;
        string? bestWord = null;

        foreach (var pair in trigramCounts.OrderByDescending(p => p.Value).Take(80))
        {
            var word = _fuzzyWords[pair.Key];
            if (Math.Abs(word.Length - token.Length) > 2)
            {
                continue;
            }

            var similarity = NameNormalizer.Similarity(token, word);
            if (similarity > bestSimilarity)
            {
                bestSimilarity = similarity;
                bestWord = word;
            }
        }

        if (bestWord is null || bestSimilarity < 0.82)
        {
            return null;
        }

        var hits = _wordHits[bestWord];
        var bestHit = hits
            .OrderBy(h => h.FromKeyword ? 1 : 0)
            .ThenBy(h => _icons[h.IconIndex].Slug.Length)
            .First();
        var icon = _icons[bestHit.IconIndex];

        var score = Math.Min(0.84, 0.55 + (bestSimilarity - 0.82) / 0.18 * 0.28);
        return new Candidate(icon, score, $"похоже на «{icon.Title}»", SuggestionKind.Fuzzy, Priority: 10, CoveredTokens: 1);
    }

    private void CollectExtensionCandidates(FolderSignals signals, List<Candidate> candidates)
    {
        foreach (var pair in signals.Extensions)
        {
            if (pair.Value <= 0)
            {
                continue;
            }

            var extension = pair.Key.Trim().ToLowerInvariant();
            if (!extension.StartsWith('.'))
            {
                extension = "." + extension;
            }

            if (extension == ".exe")
            {
                // .exe обрабатывается отдельно: берём иконку из самого файла.
                continue;
            }

            if (!IconHints.ExtensionHints.TryGetValue(extension, out var hint))
            {
                continue;
            }

            var icon = ResolveIcon(hint.Source, hint.Slug, hint.FallbackSource, hint.FallbackSlug);
            if (icon is null)
            {
                continue;
            }

            var score = 0.70 + Math.Min(0.06, pair.Value * 0.01);
            candidates.Add(new Candidate(icon, score, $"расширение {extension} → {icon.Title}", SuggestionKind.Extension, Priority: 5, CoveredTokens: 0));
        }

        if (signals.HasGitFolder)
        {
            var gitIcon = _gitBrandIcon ?? _gitFallbackIcon;
            if (gitIcon is not null)
            {
                candidates.Add(new Candidate(gitIcon, 0.74, "обнаружен репозиторий .git", SuggestionKind.Extension, Priority: 5, CoveredTokens: 0));
            }
        }
    }
}
