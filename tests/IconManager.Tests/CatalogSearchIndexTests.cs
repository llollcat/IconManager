using IconManager.Core.Models;
using IconManager.Core.Services;
using Xunit;

namespace IconManager.Tests;

public class CatalogSearchIndexTests
{
    private static readonly IReadOnlyList<CatalogIcon> Catalog = TestCatalog.Create();
    private readonly CatalogSearchIndex _index = new(Catalog);

    [Fact]
    public void Count_и_Icons_соответствуют_каталогу()
    {
        Assert.Equal(Catalog.Count, _index.Count);
        Assert.Equal(Catalog.Select(i => i.Key), _index.Icons.Select(i => i.Key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("---")]
    public void Пустой_запрос_возвращает_пустой_список(string? query) =>
        Assert.Empty(_index.Search(query));

    [Fact]
    public void Нулевой_или_отрицательный_лимит_возвращает_пустой_список()
    {
        Assert.Empty(_index.Search("github", limit: 0));
        Assert.Empty(_index.Search("github", limit: -5));
    }

    [Theory]
    [InlineData("github", "si:github")]
    [InlineData("GitHub", "si:github")]
    [InlineData("GITHUB", "si:github")]
    [InlineData("telegram", "si:telegram")]
    [InlineData("Telegram", "si:telegram")]
    [InlineData("rust", "si:rust")]
    [InlineData("kubernetes", "si:kubernetes")]
    public void Точное_совпадение_slug_или_названия_выходит_первым(string query, string expectedKey) =>
        Assert.Equal(expectedKey, _index.Search(query)[0].Key);

    [Theory]
    [InlineData("музыка", "lu:music")]
    [InlineData("Музыка", "lu:music")]
    [InlineData("файлы", "lu:files")]
    [InlineData("документы", "lu:files")]
    [InlineData("папка", "lu:folder")]
    [InlineData("покупки", "lu:shopping-cart")]
    [InlineData("корзина", "lu:trash-2")]
    [InlineData("загрузки", "lu:download")]
    public void Русские_названия_и_ключевые_слова_находятся(string query, string expectedKey)
    {
        var results = _index.Search(query);
        Assert.NotEmpty(results);
        Assert.Equal(expectedKey, results[0].Key);
    }

    [Fact]
    public void Поиск_по_нескольким_словам_требует_совпадения_всех_токенов()
    {
        var results = _index.Search("google drive");
        Assert.NotEmpty(results);
        Assert.Equal("si:googledrive", results[0].Key);

        Assert.Empty(_index.Search("google zzzzzzzz"));
        Assert.Empty(_index.Search("gibberishunknownword"));
    }

    [Fact]
    public void Поиск_по_префиксу_и_подстроке()
    {
        var prefix = _index.Search("tele");
        Assert.NotEmpty(prefix);
        Assert.Equal("si:telegram", prefix[0].Key);

        var git = _index.Search("git");
        Assert.Equal("si:git", git[0].Key);
        Assert.Contains(git, i => i.Key == "si:github");
        Assert.Contains(git, i => i.Key == "si:gitlab");
        Assert.Contains(git, i => i.Key == "lu:folder-git-2");

        // Запрос с точкой разбивается на токены "node" и "js".
        var node = _index.Search("node.js");
        Assert.NotEmpty(node);
        Assert.Equal("si:nodedotjs", node[0].Key);
    }

    [Theory]
    [InlineData("telegrm", "si:telegram")]
    [InlineData("kubernets", "si:kubernetes")]
    [InlineData("githb", "si:github")]
    public void Опечатки_находятся_нечётким_сравнением(string query, string expectedKey)
    {
        var results = _index.Search(query);
        Assert.NotEmpty(results);
        Assert.Contains(results, i => i.Key == expectedKey);
    }

    [Fact]
    public void Лимит_соблюдается()
    {
        var all = _index.Search("file", limit: 120);
        Assert.True(all.Count >= 2, "Ожидалось несколько совпадений по запросу «file».");

        var limited = _index.Search("file", limit: 2);
        Assert.Equal(2, limited.Count);
        Assert.Equal(all.Take(2).Select(i => i.Key), limited.Select(i => i.Key));

        Assert.Single(_index.Search("git", limit: 1));
    }

    [Fact]
    public void Повторяющиеся_токены_запроса_не_меняют_результат()
    {
        var once = _index.Search("git").Select(i => i.Key).ToArray();
        var twice = _index.Search("git git").Select(i => i.Key).ToArray();
        Assert.Equal(once, twice);
    }

    [Fact]
    public void Пустой_каталог_не_даёт_результатов()
    {
        var index = new CatalogSearchIndex([]);
        Assert.Equal(0, index.Count);
        Assert.Empty(index.Search("github"));
    }
}
