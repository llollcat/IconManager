using System.Globalization;
using System.Text;

namespace IconManager.Core.Services;

/// <summary>Токен имени: исходное слово и нормализованная (транслитерированная) форма.</summary>
public sealed record NameToken(string Original, string Normalized);

/// <summary>
/// Нормализация имён папок: нижний регистр, разбиение по разделителям и camelCase,
/// транслитерация кириллицы (телеграм → telegram), удаление диакритики.
/// </summary>
public static class NameNormalizer
{
    private static readonly Dictionary<char, string> Transliteration = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "e",
        ['ж'] = "zh", ['з'] = "z", ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m",
        ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u",
        ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "shch",
        ['ъ'] = "", ['ы'] = "y", ['ь'] = "", ['э'] = "e", ['ю'] = "yu", ['я'] = "ya",
        // украинские/белорусские буквы
        ['і'] = "i", ['ї'] = "yi", ['є'] = "ye", ['ґ'] = "g", ['ў'] = "u",
    };

    private static readonly char[] ExtraSeparators =
    [
        ' ', '\t', '\r', '\n', '_', '-', '.', ',', '/', '\\', '(', ')', '[', ']', '{', '}',
        '+', '&', '!', '?', ':', ';', '\'', '"', '№', '#', '@', '№', '|', '<', '>', '=',
    ];

    /// <summary>Разбивает строку на токены с сохранением исходного написания слов.</summary>
    public static IReadOnlyList<NameToken> Tokenize(string? input)
    {
        var result = new List<NameToken>();
        if (string.IsNullOrWhiteSpace(input))
        {
            return result;
        }

        var text = input.Trim();
        var current = new StringBuilder();

        void Flush()
        {
            if (current.Length == 0)
            {
                return;
            }

            var original = current.ToString();
            var normalized = NormalizeWord(original);
            if (normalized.Length > 0)
            {
                result.Add(new NameToken(original, normalized));
            }

            current.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (char.IsLetterOrDigit(c))
            {
                if (current.Length > 0 && NeedsCamelSplit(text, i))
                {
                    Flush();
                }

                current.Append(c);
            }
            else if (Array.IndexOf(ExtraSeparators, c) >= 0 || char.IsSeparator(c) || char.IsPunctuation(c) || char.IsSymbol(c))
            {
                Flush();
            }
            else
            {
                Flush();
            }
        }

        Flush();
        return result;
    }

    private static bool NeedsCamelSplit(string text, int index)
    {
        var prev = text[index - 1];
        var cur = text[index];

        if (char.IsLower(prev) && char.IsUpper(cur))
        {
            return true;
        }

        // Акронимы: "XMLParser" → "XML" + "Parser"
        if (index + 1 < text.Length && char.IsUpper(prev) && char.IsUpper(cur) && char.IsLower(text[index + 1]))
        {
            return true;
        }

        // Смена алфавита: "МоиDocuments" → "Мои" + "Documents"
        var prevCyrillic = IsCyrillic(prev);
        var curCyrillic = IsCyrillic(cur);
        return prevCyrillic != curCyrillic;
    }

    private static bool IsCyrillic(char c) => c is >= '\u0400' and <= '\u04FF';

    /// <summary>Нормализует одно слово (или строку) в транслитерированную форму [a-z0-9].</summary>
    public static string NormalizeWord(string? word)
    {
        if (string.IsNullOrWhiteSpace(word))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(word.Length);
        foreach (var raw in word.Trim().ToLowerInvariant())
        {
            if (Transliteration.TryGetValue(raw, out var replacement))
            {
                builder.Append(replacement);
                continue;
            }

            if (raw is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(raw);
                continue;
            }

            // Диакритика: é → e
            var decomposed = raw.ToString().Normalize(NormalizationForm.FormD);
            foreach (var c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
                {
                    builder.Append(c);
                }
            }
        }

        return builder.ToString();
    }

    /// <summary>Нормализованная строка: токены-транслитерации через пробел.</summary>
    public static string Normalize(string? input) =>
        string.Join(' ', Tokenize(input).Select(t => t.Normalized));

    /// <summary>Нормализованная строка без пробелов (для сравнения со slug).</summary>
    public static string Compact(string? input) =>
        string.Concat(Tokenize(input).Select(t => t.Normalized));

    /// <summary>Сходство строк (нормализованное расстояние Левенштейна) от 0 до 1.</summary>
    public static double Similarity(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
        {
            return 0;
        }

        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return 1.0;
        }

        var distance = Levenshtein(a, b);
        return 1.0 - (double)distance / Math.Max(a.Length, b.Length);
    }

    public static int Levenshtein(string a, string b)
    {
        var n = a.Length;
        var m = b.Length;
        if (n == 0)
        {
            return m;
        }

        if (m == 0)
        {
            return n;
        }

        var previous = new int[m + 1];
        var current = new int[m + 1];
        for (var j = 0; j <= m; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= n; i++)
        {
            current[0] = i;
            for (var j = 1; j <= m; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[m];
    }

    /// <summary>Все n-граммы строки (для нечёткого поиска).</summary>
    public static IEnumerable<string> GetTrigrams(string value)
    {
        if (value.Length < 3)
        {
            yield return value;
            yield break;
        }

        for (var i = 0; i <= value.Length - 3; i++)
        {
            yield return value.Substring(i, 3);
        }
    }
}
