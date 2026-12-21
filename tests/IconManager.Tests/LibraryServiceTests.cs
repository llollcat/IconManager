using System.Text;
using IconManager.Core.Models;
using IconManager.Core.Services;
using Xunit;

namespace IconManager.Tests;

public class LibraryServiceTests
{
    private static readonly byte[] FakeIco1 = [1, 2, 3, 4];
    private static readonly byte[] FakeIco2 = [5, 6, 7, 8];

    private static CatalogIcon MusicIcon => new()
    {
        Source = IconSources.Bundled,
        Slug = "music",
        Title = "Музыка",
        Hex = "8B5CF6",
    };

    private static CatalogIcon GitHubIcon => new()
    {
        Source = IconSources.SimpleIcons,
        Slug = "github",
        Title = "GitHub",
        Hex = "181717",
    };

    [Fact]
    public void Конструктор_нормализует_путь_библиотеки()
    {
        using var temp = new TempDirectory();
        var service = new LibraryService(temp.Root + Path.DirectorySeparatorChar);

        Assert.Equal(temp.Root, service.LibraryPath);
        Assert.Equal(Path.Combine(temp.Root, "icons"), service.IconsDirectory);
        Assert.Equal(Path.Combine(temp.Root, "svg"), service.SvgDirectory);
        Assert.Equal(Path.Combine(temp.Root, "library.json"), service.IndexFilePath);
        Assert.Empty(service.LoadEntries());
        Assert.False(Directory.Exists(service.IconsDirectory));
    }

    [Fact]
    public void GetVariantTag_и_имена_файлов()
    {
        Assert.Equal("tile", LibraryService.GetVariantTag(IconStyle.Tile, "8b5cf6", "8B5CF6"));
        Assert.Equal("glyph", LibraryService.GetVariantTag(IconStyle.Glyph, "181717", "181717"));
        Assert.Equal("tile-ff5722", LibraryService.GetVariantTag(IconStyle.Tile, "#FF5722", "181717"));
        Assert.Equal("glyph-3b82f6", LibraryService.GetVariantTag(IconStyle.Glyph, "3b82f6", "181717"));

        Assert.Equal("si-github-tile", LibraryService.GetFileBaseName("si", "github", IconStyle.Tile, "181717", "181717"));
        Assert.Equal("si-github-glyph-ff5722", LibraryService.GetFileBaseName("si", "github", IconStyle.Glyph, "FF5722", "181717"));
        Assert.Equal("icons/si-github-tile.ico", LibraryService.GetRelativeIcoPath("si", "github", IconStyle.Tile, "181717", "181717"));
        Assert.Equal("svg/si-github.svg", LibraryService.GetRelativeSvgPath("si", "github"));

        // Недопустимые символы заменяются, пустые части получают запасные имена.
        Assert.Equal("si-x-my-icon-glyph", LibraryService.GetFileBaseName("SI X", "My Icon!", IconStyle.Glyph, "", ""));
        Assert.Equal("ic-icon-glyph", LibraryService.GetFileBaseName("", "!!!", IconStyle.Glyph, "", ""));
        Assert.Equal("svg/ic-icon.svg", LibraryService.GetRelativeSvgPath("", "!!!"));
    }

    [Fact]
    public void AddIcon_сохраняет_ico_svg_и_запись_library_json()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"/>";

        var entry = library.AddIcon(MusicIcon, IconStyle.Tile, "8b5cf6", svg, FakeIco1);

        Assert.Equal("music", entry.Slug);
        Assert.Equal("Музыка", entry.Title);
        Assert.Equal("lu", entry.Source);
        Assert.Equal("8B5CF6", entry.Color);
        Assert.Equal("tile", entry.Style);
        Assert.Equal(IconStyle.Tile, entry.StyleValue);
        Assert.Equal("icons/lu-music-tile.ico", entry.IcoFile);
        Assert.Equal("svg/lu-music.svg", entry.SvgFile);
        Assert.Equal("lu:music:tile:8B5CF6", entry.VariantKey);

        var icoPath = library.ResolveIcoPath(entry);
        var svgPath = library.ResolveSvgPath(entry);
        Assert.Equal(temp.Combine("lib", "icons", "lu-music-tile.ico"), icoPath);
        Assert.Equal(FakeIco1, File.ReadAllBytes(icoPath));
        Assert.Equal(svg, File.ReadAllText(svgPath, Encoding.UTF8));
        Assert.True(File.Exists(library.IndexFilePath));

        var entries = library.LoadEntries();
        Assert.Single(entries);
        Assert.Equal(entry.IcoFile, entries[0].IcoFile);
        Assert.Equal("Музыка", entries[0].Title);

        // JSON в camelCase, кириллица без экранирования.
        var json = File.ReadAllText(library.IndexFilePath, Encoding.UTF8);
        Assert.Contains("\"icoFile\"", json);
        Assert.Contains("\"svgFile\"", json);
        Assert.Contains("Музыка", json);
        Assert.DoesNotContain("\\u", json);
    }

    [Fact]
    public void AddIcon_разные_цвет_и_стиль_дают_отдельные_варианты_с_общим_SVG()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        const string svg = "<svg/>";

        library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", svg, FakeIco1);
        var glyph = library.AddIcon(MusicIcon, IconStyle.Glyph, "EB5757", svg, FakeIco2);
        Assert.Equal("icons/lu-music-glyph-eb5757.ico", glyph.IcoFile);
        Assert.Equal("svg/lu-music.svg", glyph.SvgFile);

        var customTile = library.AddIcon(MusicIcon, IconStyle.Tile, "10B981", svg, FakeIco2);
        Assert.Equal("icons/lu-music-tile-10b981.ico", customTile.IcoFile);
        Assert.Equal("icons/lu-music-tile.ico", library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", svg, FakeIco1).IcoFile);

        Assert.Equal(3, library.LoadEntries().Count);
        Assert.Single(Directory.GetFiles(library.SvgDirectory, "*.svg"));
        Assert.Equal(3, Directory.GetFiles(library.IconsDirectory, "*.ico").Length);

        Assert.NotNull(library.FindVariant(IconSources.Bundled, "music", IconStyle.Tile, "8B5CF6", "8B5CF6"));
        Assert.NotNull(library.FindVariant(IconSources.Bundled, "music", IconStyle.Glyph, "eb5757", "8B5CF6"));
        Assert.NotNull(library.FindVariant(IconSources.Bundled, "music", IconStyle.Tile, "10B981", "8B5CF6"));
        Assert.Null(library.FindVariant(IconSources.Bundled, "music", IconStyle.Tile, "EF4444", "8B5CF6"));
        Assert.Null(library.FindVariant(IconSources.SimpleIcons, "music", IconStyle.Tile, "8B5CF6", "8B5CF6"));
    }

    [Fact]
    public void AddIcon_повторное_добавление_обновляет_вариант_без_дубликатов()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg/>", FakeIco1);

        var updated = library.AddIcon(MusicIcon with { Title = "Музыка (обновлено)" }, IconStyle.Tile, "8b5cf6", "<svg>2</svg>", FakeIco2);

        var entries = library.LoadEntries();
        Assert.Single(entries);
        Assert.Equal("Музыка (обновлено)", entries[0].Title);
        Assert.Equal(FakeIco2, File.ReadAllBytes(library.ResolveIcoPath(updated)));
        Assert.Equal("<svg>2</svg>", File.ReadAllText(library.ResolveSvgPath(updated), Encoding.UTF8));
    }

    [Fact]
    public void RemoveEntry_удаляет_файлы_и_держит_общий_SVG_пока_он_нужен()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        var tile = library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg/>", FakeIco1);
        var glyph = library.AddIcon(MusicIcon, IconStyle.Glyph, "8B5CF6", "<svg/>", FakeIco2);

        Assert.True(library.RemoveEntry(tile));
        Assert.False(File.Exists(library.ResolveIcoPath(tile)));
        Assert.True(File.Exists(library.ResolveSvgPath(glyph)));
        Assert.Single(library.LoadEntries());

        // Повторное удаление той же записи — false.
        Assert.False(library.RemoveEntry(tile));

        Assert.True(library.RemoveEntry(glyph));
        Assert.False(File.Exists(library.ResolveIcoPath(glyph)));
        Assert.False(File.Exists(library.ResolveSvgPath(glyph)));
        Assert.Empty(library.LoadEntries());
        Assert.Equal("[]", File.ReadAllText(library.IndexFilePath, Encoding.UTF8).Trim());
    }

    [Fact]
    public void LoadEntries_при_повреждённом_json_возвращает_пустой_список()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        Directory.CreateDirectory(library.LibraryPath);
        File.WriteAllText(library.IndexFilePath, "{ это не json", Encoding.UTF8);

        Assert.Empty(library.LoadEntries());
    }

    [Fact]
    public void MoveTo_переносит_файлы_и_записи_и_удаляет_старую_папку()
    {
        using var temp = new TempDirectory();
        var oldDir = temp.Combine("old-lib");
        var newDir = temp.Combine("new-lib");
        var library = new LibraryService(oldDir);
        library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg music/>", FakeIco1);
        library.AddIcon(GitHubIcon, IconStyle.Glyph, "181717", "<svg github/>", FakeIco2);

        var result = library.MoveTo(newDir);

        Assert.Equal(oldDir, result.OldPath);
        Assert.Equal(newDir, result.NewPath);
        Assert.Equal(2, result.MovedIcons);
        Assert.Equal(2, result.MovedSvg);
        Assert.Equal(2, result.Entries);
        Assert.Equal(newDir, library.LibraryPath);

        var moved = library.LoadEntries();
        Assert.Equal(2, moved.Count);
        Assert.All(moved, e => Assert.True(File.Exists(library.ResolveIcoPath(e))));
        Assert.All(moved, e => Assert.True(File.Exists(library.ResolveSvgPath(e))));
        Assert.Equal(FakeIco1, File.ReadAllBytes(Path.Combine(newDir, "icons", "lu-music-tile.ico")));
        Assert.Equal(FakeIco2, File.ReadAllBytes(Path.Combine(newDir, "icons", "si-github-glyph.ico")));

        // Старая папка удалена.
        Assert.False(Directory.Exists(oldDir));

        // После переноса можно находить и добавлять варианты в новой библиотеке.
        Assert.NotNull(library.FindVariant(IconSources.Bundled, "music", IconStyle.Tile, "8B5CF6", "8B5CF6"));
        library.AddIcon(MusicIcon, IconStyle.Glyph, "8B5CF6", "<svg/>", FakeIco2);
        Assert.Contains(library.LoadEntries(), e => e.IcoFile == "icons/lu-music-glyph.ico");
        Assert.True(File.Exists(Path.Combine(newDir, "icons", "lu-music-glyph.ico")));
    }

    [Fact]
    public void MoveTo_объединяет_записи_с_существующей_библиотекой()
    {
        using var temp = new TempDirectory();
        var oldDir = temp.Combine("old-lib");
        var newDir = temp.Combine("existing-lib");
        var oldLibrary = new LibraryService(oldDir);
        oldLibrary.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg/>", FakeIco1);

        var existing = new LibraryService(newDir);
        existing.AddIcon(GitHubIcon, IconStyle.Glyph, "181717", "<svg gh/>", FakeIco2);

        var result = oldLibrary.MoveTo(newDir);

        Assert.Equal(1, result.MovedIcons);
        Assert.Equal(1, result.MovedSvg);
        Assert.Equal(2, result.Entries);
        Assert.Equal(newDir, oldLibrary.LibraryPath);

        var moved = oldLibrary.LoadEntries();
        Assert.Equal(2, moved.Count);
        Assert.Contains(moved, e => e.IcoFile == "icons/lu-music-tile.ico");
        Assert.Contains(moved, e => e.IcoFile == "icons/si-github-glyph.ico");
        Assert.True(File.Exists(Path.Combine(newDir, "icons", "lu-music-tile.ico")));
        Assert.True(File.Exists(Path.Combine(newDir, "icons", "si-github-glyph.ico")));
        Assert.True(File.Exists(Path.Combine(newDir, "svg", "lu-music.svg")));
        Assert.True(File.Exists(Path.Combine(newDir, "svg", "si-github.svg")));
        Assert.False(Directory.Exists(oldDir));
    }

    [Fact]
    public void MoveTo_в_ту_же_папку_ничего_не_меняет()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg/>", FakeIco1);

        var result = library.MoveTo(temp.Combine("lib") + "\\");

        Assert.Equal(0, result.MovedIcons);
        Assert.Equal(0, result.MovedSvg);
        Assert.Equal(1, result.Entries);
        Assert.Single(library.LoadEntries());
        Assert.True(File.Exists(Path.Combine(library.IconsDirectory, "lu-music-tile.ico")));
    }

    [Fact]
    public void MoveTo_внутрь_текущей_библиотеки_запрещён()
    {
        using var temp = new TempDirectory();
        var libPath = temp.Combine("lib");
        var library = new LibraryService(libPath);
        library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg/>", FakeIco1);

        var ex = Assert.Throws<InvalidOperationException>(() => library.MoveTo(Path.Combine(libPath, "sub")));
        Assert.Contains("внутри", ex.Message);

        // Библиотека осталась на месте и работает.
        Assert.Equal(libPath, library.LibraryPath);
        Assert.Single(library.LoadEntries());
        Assert.False(Directory.Exists(Path.Combine(libPath, "sub")));
    }

    [Fact]
    public void MoveTo_в_соседнюю_папку_с_похожим_префиксом_разрешён()
    {
        using var temp = new TempDirectory();
        var oldDir = temp.Combine("lib");
        var newDir = temp.Combine("lib2");
        var library = new LibraryService(oldDir);
        library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg/>", FakeIco1);

        var result = library.MoveTo(newDir);

        Assert.Equal(newDir, result.NewPath);
        Assert.Single(library.LoadEntries());
        Assert.False(Directory.Exists(oldDir));
        Assert.True(File.Exists(Path.Combine(newDir, "icons", "lu-music-tile.ico")));
    }

    [Fact]
    public void EnsureCreated_создаёт_папку_default_рядом_с_icons_и_svg()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));

        library.EnsureCreated();

        Assert.True(Directory.Exists(library.IconsDirectory));
        Assert.True(Directory.Exists(library.SvgDirectory));
        Assert.True(Directory.Exists(library.DefaultDirectory));
        Assert.Equal(Path.Combine(library.LibraryPath, "default"), library.DefaultDirectory);
        Assert.Equal(Path.Combine(library.DefaultDirectory, "index.json"), library.DefaultManifestPath);
    }

    [Fact]
    public void AddCustomIcon_создаёт_уникальные_файлы_и_запись_library_json()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));

        var first = library.AddCustomIcon("Мой Кот", IconSources.OwnFile, FakeIco1, "<svg>cat</svg>", @"C:\cats\cat.png");
        var second = library.AddCustomIcon("Мой Кот", IconSources.OwnFile, FakeIco2);

        Assert.StartsWith("icons/file-", first.IcoFile);
        Assert.EndsWith("-native.ico", first.IcoFile);
        Assert.NotEqual(first.IcoFile, second.IcoFile);
        Assert.NotEqual(first.Slug, second.Slug);
        Assert.Equal("Мой Кот", first.Title);
        Assert.Equal("file", first.Source);
        Assert.Equal("native", first.Style);
        Assert.True(first.IsCustom);
        Assert.Equal(@"C:\cats\cat.png", first.Origin);
        Assert.Equal(FakeIco1, File.ReadAllBytes(library.ResolveIcoPath(first)));
        Assert.Equal("<svg>cat</svg>", File.ReadAllText(library.ResolveSvgPath(first), Encoding.UTF8));
        Assert.Empty(second.SvgFile);
        Assert.Equal(2, library.LoadEntries().Count);
    }

    [Fact]
    public void IndexIcons_рекурсивно_индексирует_default_и_пользовательские_подпапки()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        library.EnsureCreated();

        File.WriteAllBytes(Path.Combine(library.DefaultDirectory, "music.ico"), FakeIco1);
        File.WriteAllText(
            library.DefaultManifestPath,
            """[{"slug":"music","title":"Музыка","hex":"8b5cf6","keywords":["музыка","песни"]}]""",
            Encoding.UTF8);

        var userFolder = Path.Combine(library.LibraryPath, "Мои иконки", "Вложенная");
        Directory.CreateDirectory(userFolder);
        File.WriteAllBytes(Path.Combine(library.LibraryPath, "Мои иконки", "кот.ico"), FakeIco1);
        File.WriteAllBytes(Path.Combine(userFolder, "дом.ico"), FakeIco2);
        File.WriteAllText(Path.Combine(library.LibraryPath, "Мои иконки", "readme.txt"), "не иконка");

        var icons = library.IndexIcons();

        Assert.Equal(3, icons.Count);

        var music = Assert.Single(icons, i => i.RelativePath == "default/music.ico");
        Assert.True(music.IsDefault);
        Assert.Equal("Музыка", music.Title);
        Assert.Equal("lu", music.Source);
        Assert.Equal("music", music.Slug);
        Assert.Equal("8B5CF6", music.Hex);
        Assert.Contains("песни", music.Keywords);
        Assert.Equal("lib:default/music.ico", music.FavoriteKey);
        Assert.Equal("lib:default/music.ico", music.ToCatalogIcon().FavoriteKey);
        Assert.Equal("lu:music", music.ToCatalogIcon().Key);
        Assert.Equal("lu", music.ToCatalogIcon().Source);
        Assert.Equal(music.FullPath, music.ToCatalogIcon().FilePath);

        var cat = Assert.Single(icons, i => i.RelativePath == "Мои иконки/кот.ico");
        Assert.False(cat.IsDefault);
        Assert.False(cat.IsCustom);
        Assert.Equal("lib", cat.Source);
        Assert.Equal("кот", cat.Title);
        Assert.Equal("Мои иконки", cat.Folder);
        Assert.Equal("lib:Мои иконки/кот.ico", cat.FavoriteKey);
        Assert.Equal("lib:Мои иконки/кот.ico", cat.ToCatalogIcon().FavoriteKey);

        var house = Assert.Single(icons, i => i.RelativePath == "Мои иконки/Вложенная/дом.ico");
        Assert.Equal("Мои иконки/Вложенная", house.Folder);
        Assert.Equal("дом", house.Title);
        Assert.Equal(FakeIco2, File.ReadAllBytes(house.FullPath));
    }

    [Fact]
    public void IndexIcons_читает_метаданные_записей_library_json()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg/>", FakeIco1);
        var custom = library.AddCustomIcon("Котик", IconSources.Executable, FakeIco2, origin: @"C:\apps\cat.exe");

        var icons = library.IndexIcons();

        var music = Assert.Single(icons, i => i.RelativePath == "icons/lu-music-tile.ico");
        Assert.Equal("Музыка", music.Title);
        Assert.Equal("lu", music.Source);
        Assert.Equal("music", music.Slug);
        Assert.NotNull(music.Entry);
        Assert.NotNull(music.SvgPath);
        Assert.False(music.IsDefault);
        Assert.False(music.IsCustom);

        var cat = Assert.Single(icons, i => i.RelativePath == custom.IcoFile);
        Assert.Equal("Котик", cat.Title);
        Assert.Equal("exe", cat.Source);
        Assert.True(cat.IsCustom);
        Assert.Equal(@"C:\apps\cat.exe", cat.Origin);
    }

    [Fact]
    public void RemoveIcon_защищает_default_и_удаляет_пользовательские_файлы()
    {
        using var temp = new TempDirectory();
        var library = new LibraryService(temp.Combine("lib"));
        library.EnsureCreated();
        File.WriteAllBytes(Path.Combine(library.DefaultDirectory, "folder.ico"), FakeIco1);
        File.WriteAllText(
            library.DefaultManifestPath,
            """[{"slug":"folder","title":"Папка","hex":"F59E0B"}]""",
            Encoding.UTF8);

        var extraDir = Path.Combine(library.LibraryPath, "Мои иконки");
        Directory.CreateDirectory(extraDir);
        var extraIco = Path.Combine(extraDir, "заметка.ico");
        File.WriteAllBytes(extraIco, FakeIco2);

        var custom = library.AddCustomIcon("Котик", IconSources.OwnFile, FakeIco2);

        var icons = library.IndexIcons();
        var defaultIcon = Assert.Single(icons, i => i.IsDefault);
        var extraIcon = Assert.Single(icons, i => i.RelativePath == "Мои иконки/заметка.ico");
        var customIcon = Assert.Single(icons, i => i.RelativePath == custom.IcoFile);

        Assert.False(library.RemoveIcon(defaultIcon));
        Assert.True(File.Exists(defaultIcon.FullPath));

        Assert.True(library.RemoveIcon(extraIcon));
        Assert.False(File.Exists(extraIco));

        Assert.True(library.RemoveIcon(customIcon));
        Assert.False(File.Exists(library.ResolveIcoPath(custom)));
        Assert.Empty(library.LoadEntries());
        Assert.True(File.Exists(Path.Combine(library.DefaultDirectory, "folder.ico")));
    }

    [Fact]
    public void MoveTo_переносит_default_и_пользовательские_подпапки()
    {
        using var temp = new TempDirectory();
        var oldDir = temp.Combine("old-lib");
        var newDir = temp.Combine("new-lib");
        var library = new LibraryService(oldDir);
        library.EnsureCreated();
        library.AddIcon(MusicIcon, IconStyle.Tile, "8B5CF6", "<svg/>", FakeIco1);

        File.WriteAllBytes(Path.Combine(library.DefaultDirectory, "folder.ico"), FakeIco1);
        File.WriteAllText(library.DefaultManifestPath, """[{"slug":"folder","title":"Папка","hex":"F59E0B"}]""", Encoding.UTF8);
        var userDir = Path.Combine(library.LibraryPath, "Мои иконки");
        Directory.CreateDirectory(userDir);
        File.WriteAllBytes(Path.Combine(userDir, "кот.ico"), FakeIco2);

        var result = library.MoveTo(newDir);

        Assert.Equal(3, result.MovedIcons);
        Assert.Equal(1, result.MovedSvg);
        Assert.Equal(1, result.Entries);
        Assert.False(Directory.Exists(oldDir));
        Assert.True(File.Exists(Path.Combine(newDir, "default", "folder.ico")));
        Assert.True(File.Exists(Path.Combine(newDir, "default", "index.json")));
        Assert.True(File.Exists(Path.Combine(newDir, "Мои иконки", "кот.ico")));
        Assert.True(File.Exists(Path.Combine(newDir, "icons", "lu-music-tile.ico")));

        var icons = library.IndexIcons();
        Assert.Equal(3, icons.Count);
        Assert.Contains(icons, i => i.IsDefault && i.RelativePath == "default/folder.ico" && i.Title == "Папка");
        Assert.Contains(icons, i => i.RelativePath == "Мои иконки/кот.ico");
    }
}
