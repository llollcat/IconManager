using System.Net;
using IconManager.Core.Models;
using IconManager.Core.Services;
using IconManager.SimpleIcons;
using Xunit;

namespace IconManager.Tests;

public class SimpleIconsIndexParserTests
{
    private const string SampleIndex = """
        [
          { "title": "GitHub", "hex": "181717", "source": "https://github.com/logos" },
          { "title": "F#", "slug": "fsharp", "hex": "378BBA", "source": "https://foundation.fsharp.org/logo", "aliases": { "aka": ["F sharp"] } },
          { "title": ".ENV", "hex": "ECD53F", "source": "https://github.com/motdotla/dotenv", "aliases": { "aka": ["Dotenv"], "dupe": ["env file"] } },
          { "title": "Node.js", "hex": "5FA04E" },
          { "title": "AT&T", "hex": "#00a8e0" },
          { "title": "C++", "hex": "00599C" },
          { "title": "Über", "hex": "000000" },
          { "title": "   " },
          { "hex": "123456" },
          "not-an-object",
          { "title": "GitHub Duplicate", "slug": "GitHub", "hex": "FFFFFF" },
          { "title": "No Hex" }
        ]
        """;

    [Fact]
    public void TitleToSlug_преобразует_названия_по_правилам_Simple_Icons()
    {
        Assert.Equal("github", SimpleIconsIndexParser.TitleToSlug("GitHub"));
        Assert.Equal("1password", SimpleIconsIndexParser.TitleToSlug("1Password"));
        Assert.Equal("nodedotjs", SimpleIconsIndexParser.TitleToSlug("Node.js"));
        Assert.Equal("f", SimpleIconsIndexParser.TitleToSlug("F#"));
        Assert.Equal("dotnet", SimpleIconsIndexParser.TitleToSlug(".NET"));
        Assert.Equal("atandt", SimpleIconsIndexParser.TitleToSlug("AT&T"));
        Assert.Equal("cplusplus", SimpleIconsIndexParser.TitleToSlug("C++"));
        Assert.Equal("sandp500", SimpleIconsIndexParser.TitleToSlug("S&P 500"));
        Assert.Equal("visualstudiocode", SimpleIconsIndexParser.TitleToSlug("Visual Studio Code"));
        Assert.Equal("uber", SimpleIconsIndexParser.TitleToSlug("Über"));
        Assert.Equal("cremebrulee", SimpleIconsIndexParser.TitleToSlug("Crème Brûlée"));
        Assert.Equal("strasse", SimpleIconsIndexParser.TitleToSlug("Straße"));
        Assert.Equal("lodz", SimpleIconsIndexParser.TitleToSlug("Łódź"));
        Assert.Equal("helloworld", SimpleIconsIndexParser.TitleToSlug("  Hello,  World!  "));
        Assert.Equal(string.Empty, SimpleIconsIndexParser.TitleToSlug(""));
        Assert.Equal(string.Empty, SimpleIconsIndexParser.TitleToSlug("   "));
        Assert.Equal(string.Empty, SimpleIconsIndexParser.TitleToSlug(null));
        Assert.Equal(string.Empty, SimpleIconsIndexParser.TitleToSlug("!!!"));
    }

    [Fact]
    public void Parse_разбирает_индекс_и_пропускает_некорректные_записи()
    {
        var icons = SimpleIconsIndexParser.Parse(SampleIndex);

        Assert.Equal(8, icons.Count);
        Assert.All(icons, icon => Assert.Equal(IconSources.SimpleIcons, icon.Source));
        Assert.DoesNotContain(icons, i => i.Title == "GitHub Duplicate" || i.Title.Length == 0);

        // Сортировка по названию без учёта регистра.
        var expectedOrder = icons.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase).Select(i => i.Title).ToArray();
        Assert.Equal(expectedOrder, icons.Select(i => i.Title).ToArray());

        var github = Assert.Single(icons, i => i.Slug == "github");
        Assert.Equal("GitHub", github.Title);
        Assert.Equal("181717", github.Hex);
        Assert.Equal("https://github.com/logos", github.SourceUrl);
        Assert.Empty(github.Keywords);
        Assert.Equal("si:github", github.Key);

        // Явное поле slug имеет приоритет над вычисленным из названия.
        var fsharp = Assert.Single(icons, i => i.Slug == "fsharp");
        Assert.Equal("F#", fsharp.Title);
        Assert.Equal("378BBA", fsharp.Hex);
        Assert.Equal(["F sharp"], fsharp.Keywords);

        // Точка в названии по правилам Simple Icons превращается в "dot": .ENV → dotenv.
        var env = Assert.Single(icons, i => i.Slug == "dotenv");
        Assert.Equal(".ENV", env.Title);
        Assert.Equal(["Dotenv", "env file"], env.Keywords);

        var node = Assert.Single(icons, i => i.Slug == "nodedotjs");
        Assert.Null(node.SourceUrl);

        var att = Assert.Single(icons, i => i.Slug == "atandt");
        Assert.Equal("00A8E0", att.Hex);

        Assert.Contains(icons, i => i.Slug == "cplusplus");
        Assert.Contains(icons, i => i.Slug == "uber");

        var noHex = Assert.Single(icons, i => i.Slug == "nohex");
        Assert.Equal(ColorHex.Default, noHex.Hex);
    }

    [Fact]
    public void Parse_пустой_и_некорректный_ввод()
    {
        Assert.Throws<InvalidDataException>(() => SimpleIconsIndexParser.Parse(""));
        Assert.Throws<InvalidDataException>(() => SimpleIconsIndexParser.Parse("   "));
        Assert.Throws<InvalidDataException>(() => SimpleIconsIndexParser.Parse("{\"icons\": []}"));
        Assert.Throws<InvalidDataException>(() => SimpleIconsIndexParser.Parse("\"text\""));
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => SimpleIconsIndexParser.Parse("{not json"));
        Assert.Empty(SimpleIconsIndexParser.Parse("[]"));
    }

    [Fact]
    public void Parse_поддерживает_реальные_записи_с_явными_slug()
    {
        // Фрагмент настоящего индекса simple-icons (v16.x): часть названий не выводится в slug автоматически.
        const string realEntries = """
            [
              { "title": "Amazon Identity Access Management", "slug": "amazoniam", "hex": "DD344C", "source": "https://aws.amazon.com/architecture/icons", "guidelines": "https://aws.amazon.com/architecture/icons" },
              { "title": "Backstage", "slug": "backstage_casting", "hex": "000000", "source": "https://backstage.com" },
              { "title": "F#", "slug": "fsharp", "hex": "378BBA", "source": "https://foundation.fsharp.org/logo", "aliases": { "aka": ["F sharp"] } },
              { "title": ".ENV", "hex": "ECD53F", "source": "https://github.com/motdotla/dotenv", "aliases": { "aka": ["Dotenv"] } },
              { "title": "GitHub", "hex": "181717", "source": "https://github.com/logos" }
            ]
            """;

        var icons = SimpleIconsIndexParser.Parse(realEntries);

        Assert.Equal(5, icons.Count);
        var amazon = Assert.Single(icons, i => i.Slug == "amazoniam");
        Assert.Equal("DD344C", amazon.Hex);
        Assert.Equal("https://aws.amazon.com/architecture/icons", amazon.SourceUrl);
        Assert.Contains(icons, i => i.Slug == "backstage_casting");
        Assert.Contains(icons, i => i.Slug == "fsharp" && i.Keywords.Contains("F sharp"));
        Assert.Contains(icons, i => i.Slug == "dotenv" && i.Keywords.Contains("Dotenv"));
        Assert.Contains(icons, i => i.Slug == "github");

        // Пространство имён Simple Icons в объединённом каталоге не должно конфликтовать с кэшированными алиасами.
        var search = new CatalogSearchIndex(icons);
        Assert.Equal("github", search.Search("github")[0].Slug);
    }
}

public class SimpleIconsProviderTests
{
    private const string IndexJson = """[{"title":"GitHub","hex":"181717","source":"https://github.com/logos"},{"title":"F#","slug":"fsharp","hex":"378BBA"}]""";
    private const string GithubSvg = "<svg role=\"img\" viewBox=\"0 0 24 24\" xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M0 0h24v24z\"/></svg>";

    [Fact]
    public void LoadFromCache_без_кэша_возвращает_ноль()
    {
        using var temp = new TempDirectory();
        using var provider = new SimpleIconsProvider(new AppPaths(temp.Root));

        Assert.False(provider.HasIndex);
        Assert.Equal(0, provider.LoadFromCache());
        Assert.False(provider.HasIndex);
        Assert.Empty(provider.Icons);
    }

    [Fact]
    public async Task SyncIndexAsync_скачивает_индекс_и_сохраняет_кэш()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Root);
        var handler = new FakeHttpMessageHandler(_ => FakeHttpMessageHandler.Text(IndexJson));
        using var http = new HttpClient(handler);
        using var provider = new SimpleIconsProvider(paths, httpClient: http);

        var count = await provider.SyncIndexAsync();

        Assert.Equal(2, count);
        Assert.True(provider.HasIndex);
        Assert.Equal(["fsharp", "github"], provider.Icons.Select(i => i.Slug).ToArray());
        Assert.Single(handler.Requests);
        Assert.Equal(SimpleIconsIndexParser.IndexUrl, handler.Requests[0]);
        Assert.True(File.Exists(paths.SimpleIconsIndexCacheFile));

        // Новый экземпляр читает индекс из кэша без обращения к сети.
        var offlineHandler = new FakeHttpMessageHandler(_ => throw new InvalidOperationException("Сеть не должна использоваться."));
        using var offlineHttp = new HttpClient(offlineHandler);
        using var offline = new SimpleIconsProvider(paths, httpClient: offlineHttp);

        Assert.Equal(2, offline.LoadFromCache());
        Assert.True(offline.HasIndex);
        Assert.Empty(offlineHandler.Requests);
        Assert.Equal("F#", offline.Icons[0].Title);
        Assert.Equal("378BBA", offline.Icons[0].Hex);
    }

    [Fact]
    public async Task SyncIndexAsync_при_ошибках_сохраняет_прежний_индекс_и_кэш()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Root);
        var mode = "ok";
        var handler = new FakeHttpMessageHandler(_ => mode switch
        {
            "ok" => FakeHttpMessageHandler.Text(IndexJson),
            "http" => FakeHttpMessageHandler.Text("error", HttpStatusCode.InternalServerError, "text/plain"),
            "empty" => FakeHttpMessageHandler.Text("[]"),
            _ => FakeHttpMessageHandler.Text("{not json"),
        });
        using var http = new HttpClient(handler);
        using var provider = new SimpleIconsProvider(paths, httpClient: http);

        Assert.Equal(2, await provider.SyncIndexAsync());
        Assert.Null(provider.LastSyncError);
        Assert.Equal("jsDelivr", provider.LastIndexSource);
        var cached = File.ReadAllText(paths.SimpleIconsIndexCacheFile);
        var baseRequests = handler.Requests.Count;
        var requestsPerSync = SimpleIconsIndexParser.IndexUrls.Count + 1;
        Assert.Equal(1, baseRequests);

        mode = "http";
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.SyncIndexAsync());
        Assert.Equal(2, provider.Icons.Count);
        Assert.NotNull(provider.LastSyncError);
        Assert.Contains("jsDelivr", provider.LastSyncError);
        Assert.Contains("npm-пакет", provider.LastSyncError);
        Assert.Equal(baseRequests + requestsPerSync, handler.Requests.Count);

        mode = "empty";
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.SyncIndexAsync());
        Assert.Equal(2, provider.Icons.Count);
        Assert.Equal(baseRequests + requestsPerSync * 2, handler.Requests.Count);

        mode = "bad";
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.SyncIndexAsync());
        Assert.Equal(2, provider.Icons.Count);
        Assert.Equal(baseRequests + requestsPerSync * 3, handler.Requests.Count);
        Assert.Equal(cached, File.ReadAllText(paths.SimpleIconsIndexCacheFile));

        // Успешная синхронизация сбрасывает прошлую ошибку.
        mode = "ok";
        Assert.Equal(2, await provider.SyncIndexAsync());
        Assert.Null(provider.LastSyncError);
    }

    [Fact]
    public async Task SyncIndexAsync_переключается_на_резервный_источник()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Root);
        var handler = new FakeHttpMessageHandler(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url == SimpleIconsIndexParser.IndexUrls[0])
            {
                return FakeHttpMessageHandler.Text("bad gateway", HttpStatusCode.BadGateway, "text/plain");
            }

            return FakeHttpMessageHandler.Text(IndexJson);
        });
        using var http = new HttpClient(handler);
        using var provider = new SimpleIconsProvider(paths, httpClient: http);

        var count = await provider.SyncIndexAsync();

        Assert.Equal(2, count);
        Assert.Equal("GitHub raw", provider.LastIndexSource);
        Assert.Null(provider.LastSyncError);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(SimpleIconsIndexParser.IndexUrls[0], handler.Requests[0]);
        Assert.Equal(SimpleIconsIndexParser.IndexUrls[1], handler.Requests[1]);
    }

    [Fact]
    public async Task SyncIndexAsync_скачивает_индекс_из_npm_пакета()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Root);
        var tarball = CreateTarball(("package/data/simple-icons.json", IndexJson), ("package/icons/github.svg", GithubSvg));
        var handler = new FakeHttpMessageHandler(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url == SimpleIconsIndexParser.TarballUrl)
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(tarball) };
            }

            return FakeHttpMessageHandler.Text("not found", HttpStatusCode.NotFound, "text/plain");
        });
        using var http = new HttpClient(handler);
        using var provider = new SimpleIconsProvider(paths, httpClient: http);

        var count = await provider.SyncIndexAsync();

        Assert.Equal(2, count);
        Assert.Equal("npm-пакет", provider.LastIndexSource);
        Assert.Null(provider.LastSyncError);
        Assert.Equal(SimpleIconsIndexParser.IndexUrls.Count + 1, handler.Requests.Count);
        Assert.Equal(SimpleIconsIndexParser.TarballUrl, handler.Requests[^1]);
        Assert.Equal(IndexJson, await File.ReadAllTextAsync(paths.SimpleIconsIndexCacheFile));
    }

    private static byte[] CreateTarball(params (string Name, string Content)[] entries)
    {
        using var output = new MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(output, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        using (var writer = new System.Formats.Tar.TarWriter(gzip, System.Formats.Tar.TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(content);
                var entry = new System.Formats.Tar.PaxTarEntry(System.Formats.Tar.TarEntryType.RegularFile, name)
                {
                    DataStream = new MemoryStream(bytes),
                };
                writer.WriteEntry(entry);
            }
        }

        return output.ToArray();
    }

    [Fact]
    public async Task GetSvgAsync_скачивает_с_CDN_и_кэширует()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Root);
        var handler = new FakeHttpMessageHandler(_ => FakeHttpMessageHandler.Text(GithubSvg, mediaType: "image/svg+xml"));
        using var http = new HttpClient(handler);
        using var provider = new SimpleIconsProvider(paths, httpClient: http);
        var icon = TestCatalog.SimpleIcon("github", "GitHub", "181717");

        var first = await provider.GetSvgAsync(icon);

        Assert.Equal(GithubSvg, first);
        Assert.Equal("https://cdn.simpleicons.org/github/181717", handler.Requests[0]);
        var cachePath = provider.GetSvgCachePath("github");
        Assert.Equal(Path.Combine(paths.SimpleIconsSvgCacheDirectory, "github.svg"), cachePath);
        Assert.True(File.Exists(cachePath));
        Assert.Equal(GithubSvg, File.ReadAllText(cachePath));

        // Повторный запрос берёт SVG из кэша.
        var second = await provider.GetSvgAsync(icon);
        Assert.Equal(GithubSvg, second);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetSvgAsync_перекачивает_повреждённый_кэш_и_нормализует_цвет()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Root);
        Directory.CreateDirectory(paths.SimpleIconsSvgCacheDirectory);
        File.WriteAllText(Path.Combine(paths.SimpleIconsSvgCacheDirectory, "telegram.svg"), "<html>not svg</html>");
        var handler = new FakeHttpMessageHandler(_ => FakeHttpMessageHandler.Text(GithubSvg, mediaType: "image/svg+xml"));
        using var http = new HttpClient(handler);
        using var provider = new SimpleIconsProvider(paths, httpClient: http);
        var icon = TestCatalog.SimpleIcon("telegram", "Telegram", "26a5e4");

        var svg = await provider.GetSvgAsync(icon);

        Assert.Equal(GithubSvg, svg);
        Assert.Single(handler.Requests);
        Assert.Equal("https://cdn.simpleicons.org/telegram/26A5E4", handler.Requests[0]);
        Assert.Equal(GithubSvg, File.ReadAllText(provider.GetSvgCachePath("telegram")));
    }

    [Fact]
    public async Task GetSvgAsync_при_ошибке_cdn_берёт_SVG_из_npm_пакета()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Root);
        var handler = new FakeHttpMessageHandler(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url.StartsWith("https://cdn.simpleicons.org/", StringComparison.Ordinal))
            {
                return FakeHttpMessageHandler.Text("not found", HttpStatusCode.NotFound, "text/plain");
            }

            return FakeHttpMessageHandler.Text(GithubSvg, mediaType: "image/svg+xml");
        });
        using var http = new HttpClient(handler);
        using var provider = new SimpleIconsProvider(paths, httpClient: http);
        var icon = TestCatalog.SimpleIcon("slack", "Slack", "4A154B");

        var svg = await provider.GetSvgAsync(icon);

        Assert.Equal(GithubSvg, svg);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("https://cdn.simpleicons.org/slack/4A154B", handler.Requests[0]);
        Assert.Equal(
            $"https://cdn.jsdelivr.net/npm/simple-icons@{SimpleIconsIndexParser.PackageVersion}/icons/slack.svg",
            handler.Requests[1]);
        Assert.Equal(GithubSvg, File.ReadAllText(provider.GetSvgCachePath("slack")));

        // Повторный запрос уже не обращается к сети.
        await provider.GetSvgAsync(icon);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task GetSvgAsync_ошибки()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Root);
        var handler = new FakeHttpMessageHandler(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url.Contains("badhtml", StringComparison.Ordinal))
            {
                return FakeHttpMessageHandler.Text("<html>oops</html>", mediaType: "text/html");
            }

            return FakeHttpMessageHandler.Text("not found", HttpStatusCode.NotFound, "text/plain");
        });
        using var http = new HttpClient(handler);
        using var provider = new SimpleIconsProvider(paths, httpClient: http);

        var bundled = new CatalogIcon { Source = IconSources.Bundled, Slug = "music", Title = "Music", Hex = "8B5CF6" };
        await Assert.ThrowsAsync<ArgumentException>(() => provider.GetSvgAsync(bundled));
        Assert.Empty(handler.Requests);

        // Все источники вернули 404 — наружу выходит ошибка HTTP.
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.GetSvgAsync(TestCatalog.SimpleIcon("missing", "Missing", "000000")));
        Assert.Equal(SimpleIconsIndexParser.SvgUrlTemplates.Count, handler.Requests.Count);

        // Все источники вернули HTML вместо SVG — ошибка, в кэш ничего не пишется.
        var failingBadHtml = SimpleIconsIndexParser.SvgUrlTemplates.Count;
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.GetSvgAsync(TestCatalog.SimpleIcon("badhtml", "Bad", "000000")));
        Assert.Equal(failingBadHtml * 2, handler.Requests.Count);
        Assert.False(File.Exists(provider.GetSvgCachePath("badhtml")));
    }
}
