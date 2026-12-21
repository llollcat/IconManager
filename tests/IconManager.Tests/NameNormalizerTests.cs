using IconManager.Core.Services;
using Xunit;

namespace IconManager.Tests;

public class NameNormalizerTests
{
    [Theory]
    [InlineData("телеграм", "telegram")]
    [InlineData("Телеграм", "telegram")]
    [InlineData("музыка", "muzyka")]
    [InlineData("учёба", "ucheba")]
    [InlineData("щёлк", "shchelk")]
    [InlineData("Café", "cafe")]
    [InlineData("JIRA", "jira")]
    public void NormalizeWord_транслитерирует_и_приводит_к_нижнему_регистру(string input, string expected) =>
        Assert.Equal(expected, NameNormalizer.NormalizeWord(input));

    [Fact]
    public void NormalizeWord_пустые_значения()
    {
        Assert.Equal(string.Empty, NameNormalizer.NormalizeWord(null));
        Assert.Equal(string.Empty, NameNormalizer.NormalizeWord("   "));
        Assert.Equal(string.Empty, NameNormalizer.NormalizeWord("---"));
    }

    [Fact]
    public void Tokenize_разбивает_по_разделителям_с_сохранением_оригинала()
    {
        var tokens = NameNormalizer.Tokenize("Мои Документы");
        Assert.Equal(2, tokens.Count);
        Assert.Equal("Мои", tokens[0].Original);
        Assert.Equal("moi", tokens[0].Normalized);
        Assert.Equal("Документы", tokens[1].Original);
        Assert.Equal("dokumenty", tokens[1].Normalized);
    }

    [Fact]
    public void Tokenize_разбивает_camelCase_и_акронимы()
    {
        Assert.Equal(["XML", "Parser"], NameNormalizer.Tokenize("XMLParser").Select(t => t.Original).ToArray());
        Assert.Equal(["xml", "parser"], NameNormalizer.Tokenize("XMLParser").Select(t => t.Normalized).ToArray());

        // Смена алфавита: "МоиDocuments" → "Мои" + "Documents".
        Assert.Equal(["Мои", "Documents"], NameNormalizer.Tokenize("МоиDocuments").Select(t => t.Original).ToArray());
    }

    [Fact]
    public void Tokenize_разбивает_комбинированные_разделители()
    {
        var tokens = NameNormalizer.Tokenize("2024-Отчёты (финал) [v2]");
        Assert.Equal(["2024", "Отчёты", "финал", "v2"], tokens.Select(t => t.Original).ToArray());
        Assert.Equal(["2024", "otchety", "final", "v2"], tokens.Select(t => t.Normalized).ToArray());
    }

    [Fact]
    public void Normalize_и_Compact_склеивают_токены()
    {
        Assert.Equal("moi dokumenty", NameNormalizer.Normalize("Мои Документы"));
        Assert.Equal("moidokumenty", NameNormalizer.Compact("Мои Документы"));
        Assert.Equal(string.Empty, NameNormalizer.Normalize(null));
        Assert.Equal(string.Empty, NameNormalizer.Compact(""));
    }

    [Theory]
    [InlineData("github", "github", 1.0)]
    [InlineData("github", "gitgub", 5.0 / 6.0)]
    [InlineData("kubernets", "kubernetes", 0.9)]
    [InlineData("abc", "xyz", 0.0)]
    public void Similarity_считает_нормализованное_расстояние(string a, string b, double expected) =>
        Assert.Equal(expected, NameNormalizer.Similarity(a, b), precision: 6);

    [Fact]
    public void Similarity_пустые_строки_дают_ноль()
    {
        Assert.Equal(0, NameNormalizer.Similarity("", "abc"));
        Assert.Equal(0, NameNormalizer.Similarity("abc", ""));
    }

    [Fact]
    public void Levenshtein_известные_примеры()
    {
        Assert.Equal(3, NameNormalizer.Levenshtein("kitten", "sitting"));
        Assert.Equal(0, NameNormalizer.Levenshtein("same", "same"));
        Assert.Equal(4, NameNormalizer.Levenshtein("", "test"));
        Assert.Equal(4, NameNormalizer.Levenshtein("test", ""));
    }

    [Fact]
    public void GetTrigrams_возвращает_все_тройки_и_короткие_строки()
    {
        Assert.Equal(["abc", "bcd", "cde"], NameNormalizer.GetTrigrams("abcde").ToArray());
        Assert.Equal(["ab"], NameNormalizer.GetTrigrams("ab").ToArray());
        Assert.Equal(["abc"], NameNormalizer.GetTrigrams("abc").ToArray());
    }
}
