using System.Text;
using IconManager.Core.Models;
using IconManager.Core.Services;
using Xunit;

namespace IconManager.Tests;

public class ColorHexTests
{
    [Theory]
    [InlineData(null, "3B82F6")]
    [InlineData("", "3B82F6")]
    [InlineData("   ", "3B82F6")]
    [InlineData("3b82f6", "3B82F6")]
    [InlineData("  #ff0000  ", "FF0000")]
    [InlineData("abc", "AABBCC")]
    [InlineData("#ABC", "AABBCC")]
    [InlineData("80FF0000", "FF0000")]
    [InlineData("zzzzzz", "3B82F6")]
    [InlineData("12345", "3B82F6")]
    [InlineData("1234567", "3B82F6")]
    public void Normalize_приводит_цвет_к_RRGGBB(string? input, string expected) =>
        Assert.Equal(expected, ColorHex.Normalize(input));

    [Theory]
    [InlineData("3B82F6", true)]
    [InlineData("#3b82f6", true)]
    [InlineData("abc", false)]
    [InlineData("80FF0000", false)]
    [InlineData("GGGGGG", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValid_проверяет_шестизначный_формат(string? input, bool expected) =>
        Assert.Equal(expected, ColorHex.IsValid(input));

    [Fact]
    public void GetLuminance_и_ToRgb()
    {
        Assert.Equal(1.0, ColorHex.GetLuminance("FFFFFF"), precision: 6);
        Assert.Equal(0.0, ColorHex.GetLuminance("000000"), precision: 6);
        Assert.Equal(0.2126, ColorHex.GetLuminance("FF0000"), precision: 4);
        Assert.Equal(0.7152, ColorHex.GetLuminance("00FF00"), precision: 4);
        Assert.Equal(0.0722, ColorHex.GetLuminance("0000FF"), precision: 4);

        Assert.Equal(((byte)0x3B, (byte)0x82, (byte)0xF6), ColorHex.ToRgb("3b82f6"));
        // Некорректный цвет заменяется значением по умолчанию.
        Assert.Equal(((byte)0x3B, (byte)0x82, (byte)0xF6), ColorHex.ToRgb("not-a-color"));
    }

    [Fact]
    public void Palette_содержит_корректные_уникальные_цвета()
    {
        Assert.NotEmpty(ColorHex.Palette);
        Assert.Equal(ColorHex.Palette.Count, ColorHex.Palette.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(ColorHex.Palette, color =>
        {
            Assert.True(ColorHex.IsValid(color), color);
            Assert.Equal(color, ColorHex.Normalize(color));
        });
    }
}

public class IconStyleExtensionsTests
{
    [Fact]
    public void ToKey_и_Parse()
    {
        Assert.Equal("glyph", IconStyle.Glyph.ToKey());
        Assert.Equal("tile", IconStyle.Tile.ToKey());
        Assert.Equal(IconStyle.Tile, IconStyleExtensions.Parse("tile"));
        Assert.Equal(IconStyle.Tile, IconStyleExtensions.Parse("TILE"));
        Assert.Equal(IconStyle.Glyph, IconStyleExtensions.Parse("glyph"));
        Assert.Equal(IconStyle.Glyph, IconStyleExtensions.Parse(null));
        Assert.Equal(IconStyle.Glyph, IconStyleExtensions.Parse(""));
        Assert.Equal(IconStyle.Glyph, IconStyleExtensions.Parse("unknown"));
    }

    [Fact]
    public void Отображаемые_названия()
    {
        Assert.Contains("Плитка", IconStyle.Tile.GetDisplayName());
        Assert.Contains("Глиф", IconStyle.Glyph.GetDisplayName());
        Assert.Equal("Плитка · #3B82F6", IconStyle.Tile.GetShortDescription("3B82F6"));
        Assert.Equal("Глиф · #3B82F6", IconStyle.Glyph.GetShortDescription("3B82F6"));
    }
}

public class IconResourceValueTests
{
    [Theory]
    [InlineData("C:\\icons\\a.ico,0", "C:\\icons\\a.ico", 0)]
    [InlineData("C:\\icons\\a.ico,12", "C:\\icons\\a.ico", 12)]
    [InlineData("C:\\icons\\a.ico,-1", "C:\\icons\\a.ico", -1)]
    [InlineData("\"C:\\my icons\\a.ico\", 3", "C:\\my icons\\a.ico", 3)]
    [InlineData("C:\\icons\\a.ico", "C:\\icons\\a.ico", 0)]
    [InlineData("C:\\a,b\\icon.ico, 2", "C:\\a,b\\icon.ico", 2)]
    [InlineData("C:\\a,b\\icon.ico", "C:\\a,b\\icon.ico", 0)]
    [InlineData("  C:\\icons\\a.ico , 5  ", "C:\\icons\\a.ico", 5)]
    public void Parse_разбирает_путь_и_индекс(string raw, string expectedPath, int expectedIndex)
    {
        var value = IconResourceValue.Parse(raw);
        Assert.Equal(expectedPath, value.Path);
        Assert.Equal(expectedIndex, value.Index);
        Assert.Equal(raw.Trim(), value.Raw);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_пустого_значения(string? raw)
    {
        var value = IconResourceValue.Parse(raw);
        Assert.Equal(string.Empty, value.Path);
        Assert.Equal(0, value.Index);
        Assert.Equal(string.Empty, value.Raw);
    }

    [Fact]
    public void Format_и_Parse_обратимы()
    {
        var formatted = IconResourceValue.Format(@"C:\Библиотека, иконок\si-github-tile.ico", 0);
        Assert.Equal(@"C:\Библиотека, иконок\si-github-tile.ico,0", formatted);

        var parsed = IconResourceValue.Parse(formatted);
        Assert.Equal(@"C:\Библиотека, иконок\si-github-tile.ico", parsed.Path);
        Assert.Equal(0, parsed.Index);
        Assert.Equal(formatted, parsed.Raw);
    }
}

public class LibraryPathRepairTests
{
    [Fact]
    public void TryRemapIconPath_переносит_путь_по_префиксу_старой_библиотеки()
    {
        using var temp = new TempDirectory();
        var oldRoot = temp.Combine("old");
        var newRoot = temp.Combine("new");
        Directory.CreateDirectory(Path.Combine(oldRoot, "icons"));
        Directory.CreateDirectory(Path.Combine(newRoot, "icons"));
        var oldIco = Path.Combine(oldRoot, "icons", "si-github-tile.ico");
        var newIco = Path.Combine(newRoot, "icons", "si-github-tile.ico");
        File.WriteAllBytes(oldIco, [1, 2, 3]);
        File.WriteAllBytes(newIco, [4, 5, 6]);

        var remapped = LibraryPathRepair.TryRemapIconPath(oldIco, oldRoot, newRoot, Path.Combine(newRoot, "icons"), out var mapped);

        Assert.True(remapped);
        Assert.Equal(newIco, mapped);

        // Если файл уже указывает на актуальный путь — менять нечего.
        Assert.False(LibraryPathRepair.TryRemapIconPath(newIco, oldRoot, newRoot, Path.Combine(newRoot, "icons"), out _));
    }

    [Fact]
    public void TryRemapIconPath_ищет_файл_по_имени_когда_старый_путь_недоступен()
    {
        using var temp = new TempDirectory();
        var oldRoot = temp.Combine("old");
        var newRoot = temp.Combine("new");
        var newIcons = Path.Combine(newRoot, "icons");
        Directory.CreateDirectory(newIcons);
        var newIco = Path.Combine(newIcons, "si-github-tile.ico");
        File.WriteAllBytes(newIco, [4, 5, 6]);

        var missingOldIco = Path.Combine(oldRoot, "icons", "si-github-tile.ico");
        Assert.True(LibraryPathRepair.TryRemapIconPath(missingOldIco, oldRoot, newRoot, newIcons, out var mapped));
        Assert.Equal(newIco, mapped);

        // Старый корень неизвестен — всё равно находим по имени файла.
        Assert.True(LibraryPathRepair.TryRemapIconPath(missingOldIco, null, newRoot, newIcons, out mapped));
        Assert.Equal(newIco, mapped);
    }

    [Fact]
    public void TryRemapIconPath_возвращает_false_если_ничего_не_найдено()
    {
        using var temp = new TempDirectory();
        var oldRoot = temp.Combine("old");
        var newRoot = temp.Combine("new");
        var newIcons = Path.Combine(newRoot, "icons");
        Directory.CreateDirectory(newIcons);

        Assert.False(LibraryPathRepair.TryRemapIconPath("", oldRoot, newRoot, newIcons, out _));
        Assert.False(LibraryPathRepair.TryRemapIconPath("   ", oldRoot, newRoot, newIcons, out _));
        Assert.False(LibraryPathRepair.TryRemapIconPath(Path.Combine(oldRoot, "icons", "gone.ico"), oldRoot, newRoot, newIcons, out _));

        // Существующий файл вне старой библиотеки не трогаем.
        var existing = temp.CreateFile("other\\custom.ico", "ico");
        Assert.False(LibraryPathRepair.TryRemapIconPath(existing, oldRoot, newRoot, newIcons, out _));

        // Похожий префикс папки не считается вложенностью, а файла с таким именем в новой библиотеке нет.
        File.WriteAllBytes(Path.Combine(newIcons, "si-github-tile.ico"), [1]);
        var sibling = temp.Combine("old-extra", "icons", "custom.ico");
        Assert.False(LibraryPathRepair.TryRemapIconPath(sibling, oldRoot, newRoot, newIcons, out _));
    }
}

public class ContextMenuArgumentsTests
{
    [Fact]
    public void ExtractFolders_пустой_ввод()
    {
        Assert.Empty(ContextMenuArguments.ExtractFolders(null));
        Assert.Empty(ContextMenuArguments.ExtractFolders([]));
        Assert.Empty(ContextMenuArguments.ExtractFolders(["", "   ", "--context-menu", "--unknown", "-x"]));
    }

    [Fact]
    public void ExtractFolders_извлекает_существующие_папки_и_флаги()
    {
        using var temp = new TempDirectory();
        var dirA = temp.CreateDirectory("A");
        var dirB = temp.CreateDirectory("B", "Папка с пробелами");
        var file = temp.CreateFile("file.txt", "x");
        var missing = temp.Combine("missing");

        var result = ContextMenuArguments.ExtractFolders(
        [
            "--context-menu",
            missing,
            dirA + "\\",
            "--other",
            file,
            dirB,
            "\"" + dirA + "\"",
        ]);

        Assert.Equal([dirA, dirB], result);
    }

    [Fact]
    public void ExtractFolders_поддерживает_форму_с_равно()
    {
        using var temp = new TempDirectory();
        var dir = temp.CreateDirectory("Папка");

        Assert.Equal([dir], ContextMenuArguments.ExtractFolders(["--context-menu=" + dir]));
        Assert.Equal([dir], ContextMenuArguments.ExtractFolders(["--CONTEXT-MENU=" + dir + "\\"]));
    }

    [Fact]
    public void ExtractFolders_извлекает_существующие_ярлыки_и_отбрасывает_остальные_файлы()
    {
        using var temp = new TempDirectory();
        var dir = temp.CreateDirectory("Папка");
        var shortcut = temp.CreateFile("Программа.lnk", "lnk");
        var text = temp.CreateFile("заметка.txt", "x");
        var missingShortcut = temp.Combine("нет.lnk");

        var result = ContextMenuArguments.ExtractFolders(
        [
            "--context-menu",
            dir,
            shortcut,
            text,
            missingShortcut,
            "\"" + shortcut + "\"",
        ]);

        Assert.Equal([dir, shortcut], result);
    }

    [Fact]
    public void ExtractFolders_удаляет_дубликаты_без_учёта_регистра()
    {
        using var temp = new TempDirectory();
        var dir = temp.CreateDirectory("Dup");

        var result = ContextMenuArguments.ExtractFolders([dir, dir.ToUpperInvariant() + "\\", dir + "/"]);

        Assert.Single(result);
        Assert.Equal(dir, result[0]);
    }

    [Fact]
    public void ExtractFolders_пропускает_корзину_и_её_пути()
    {
        using var temp = new TempDirectory();
        var dir = temp.CreateDirectory("Обычная");
        var recycleLike = temp.CreateDirectory("$Recycle.Bin", "S-1-5-21");

        var result = ContextMenuArguments.ExtractFolders(
        [
            "--context-menu",
            "shell:RecycleBinFolder",
            "::{645FF040-5081-101B-9F08-00AA002F954E}",
            @"C:\$Recycle.Bin",
            recycleLike,
            dir,
        ]);

        Assert.Equal([dir], result);
    }
}

public class DefaultAppearanceTests
{
    [Fact]
    public void ResolveStyle_и_ResolveColorMode_защищают_от_некорректных_значений()
    {
        var settings = new AppSettings
        {
            DefaultStyle = (IconStyle)99,
            DefaultColorMode = (DefaultColorMode)99,
            DefaultColorHex = "not-a-color",
        };

        Assert.Equal(IconStyle.Tile, DefaultAppearance.ResolveStyle(settings));
        Assert.Equal(DefaultColorMode.Brand, DefaultAppearance.ResolveColorMode(settings));
        Assert.Equal("123456", DefaultAppearance.ResolveColor(settings, "#123456"));
        Assert.Equal(ColorHex.Default, DefaultAppearance.ResolveColor(settings, "not-a-color"));
    }

    [Fact]
    public void ResolveColor_режим_фирменного_цвета_берёт_цвет_иконки()
    {
        var settings = new AppSettings { DefaultColorMode = DefaultColorMode.Brand };

        Assert.Equal("123456", DefaultAppearance.ResolveColor(settings, "#123456"));
        Assert.Equal(ColorHex.Default, DefaultAppearance.ResolveColor(settings, null));
        Assert.Equal(ColorHex.Default, DefaultAppearance.ResolveColor(settings, "not-a-color"));
    }

    [Fact]
    public void ResolveColor_режим_выбранного_цвета_игнорирует_цвет_иконки()
    {
        var settings = new AppSettings
        {
            DefaultColorMode = DefaultColorMode.Selected,
            DefaultColorHex = "#ec4899",
        };

        Assert.Equal("EC4899", DefaultAppearance.ResolveColor(settings, "123456"));
        Assert.Equal("EC4899", DefaultAppearance.ResolveColor(settings, null));

        settings.DefaultColorHex = "not-a-color";
        Assert.Equal(ColorHex.Default, DefaultAppearance.ResolveColor(settings, "123456"));
    }

    [Fact]
    public void ResolveColor_режим_случайного_цвета_выбирает_цвет_из_палитры()
    {
        var settings = new AppSettings { DefaultColorMode = DefaultColorMode.Random };
        var random = new Random(12345);

        for (var i = 0; i < 20; i++)
        {
            var color = DefaultAppearance.ResolveColor(settings, "123456", random);
            Assert.Contains(color, ColorHex.Palette);
            Assert.Equal(ColorHex.Normalize(color), color);
        }

        Assert.Contains(DefaultAppearance.RandomColor(new Random(7)), ColorHex.Palette);
    }
}

public class RecycleBinTests
{
    [Theory]
    [InlineData("shell:RecycleBinFolder")]
    [InlineData("SHELL:RECYCLEBINfolder")]
    [InlineData("::{645FF040-5081-101B-9F08-00AA002F954E}")]
    [InlineData("::{645FF040-5081-101B-9F08-00AA002F954E}\\$Recycle.Bin")]
    [InlineData("{B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC}")]
    [InlineData(@"C:\$Recycle.Bin")]
    [InlineData(@"C:\$Recycle.Bin\S-1-5-21-1000")]
    [InlineData(@"D:\RECYCLER\S-1-5-21")]
    [InlineData(@"C:\RECYCLED")]
    public void Определяет_корзину_и_её_пути(string path) =>
        Assert.True(RecycleBin.IsRecycleBinPath(path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\Users\tester\Documents")]
    [InlineData(@"C:\RecycleBinBackup")]
    [InlineData(@"C:\My$Recycle.Bin")]
    [InlineData(@"\\server\share\Папка")]
    public void Обычные_пути_не_считаются_корзиной(string? path) =>
        Assert.False(RecycleBin.IsRecycleBinPath(path));
}

public class FolderSignalScannerTests
{
    [Fact]
    public void Scan_собирает_расширения_верхнего_уровня_и_наличие_git()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.cs", "1");
        temp.CreateFile("b.CS", "2");
        temp.CreateFile("c.txt", "3");
        temp.CreateFile("noext", "4");
        temp.CreateFile("sub\\inner.cs", "5");
        temp.CreateDirectory(".git");

        var signals = FolderSignalScanner.Scan(temp.Root);

        Assert.True(signals.HasGitFolder);
        Assert.Equal(2, signals.Extensions[".cs"]);
        Assert.Equal(1, signals.Extensions[".txt"]);
        Assert.Equal(2, signals.Extensions.Count);
        Assert.False(signals.Extensions.ContainsKey(".git"));
    }

    [Fact]
    public void Scan_распознаёт_git_как_файл_и_пустую_папку()
    {
        using var temp = new TempDirectory();
        var empty = temp.CreateDirectory("empty");
        var emptySignals = FolderSignalScanner.Scan(empty);
        Assert.False(emptySignals.HasGitFolder);
        Assert.Empty(emptySignals.Extensions);

        temp.CreateFile("worktree\\.git", "gitdir: ../.git/worktrees/x");
        var worktree = Path.Combine(temp.Root, "worktree");
        Assert.True(FolderSignalScanner.Scan(worktree).HasGitFolder);
    }

    [Fact]
    public void Scan_с_резолвером_учитывает_ярлык_на_exe()
    {
        using var temp = new TempDirectory();
        var folder = temp.CreateDirectory("Apps");
        var exe = temp.CreateFile("Elsewhere\\Tool.exe", "MZ");
        var lnk = temp.CreateFile("Apps\\Tool.lnk", "lnk");
        var otherLnk = temp.CreateFile("Apps\\Docs.lnk", "lnk");
        temp.CreateFile("Apps\\unins000.lnk", "lnk");

        string? Resolver(string path) =>
            Path.GetFileName(path).ToLowerInvariant() switch
            {
                "tool.lnk" => exe,
                "unins000.lnk" => temp.Combine("Elsewhere\\unins000.exe"),
                "docs.lnk" => temp.CreateDirectory("Docs"),
                _ => null,
            };

        var signals = FolderSignalScanner.Scan(folder, Resolver);

        Assert.True(signals.HasExecutable);
        Assert.Equal([exe], signals.ExecutableFiles);
        Assert.Equal(3, signals.Extensions[".lnk"]);
        Assert.False(FolderSignalScanner.Scan(folder).HasExecutable);
    }

    [Fact]
    public void Scan_несуществующей_папки_возвращает_пустые_сигналы()
    {
        using var temp = new TempDirectory();
        var signals = FolderSignalScanner.Scan(temp.Combine("missing"));
        Assert.False(signals.HasGitFolder);
        Assert.Empty(signals.Extensions);
    }
}

public class AppPathsTests
{
    [Fact]
    public void Пути_вычисляются_от_корня()
    {
        using var temp = new TempDirectory();
        var root = temp.Combine("data");
        var paths = new AppPaths(root);

        Assert.Equal(Path.GetFullPath(root), paths.RootDirectory);
        Assert.Equal(Path.Combine(root, "settings.json"), paths.SettingsFile);
        Assert.Equal(Path.Combine(root, "cache"), paths.CacheDirectory);
        Assert.Equal(Path.Combine(root, "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(root, "cache", "simple-icons.json"), paths.SimpleIconsIndexCacheFile);
        Assert.Equal(Path.Combine(root, "cache", "svg"), paths.SimpleIconsSvgCacheDirectory);
        Assert.False(Directory.Exists(paths.CacheDirectory));
    }

    [Fact]
    public void Пути_по_умолчанию()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(Path.Combine(local, "Icon Manager"), AppPaths.Default.RootDirectory);

        var library = AppPaths.GetDefaultLibraryPath();
        Assert.True(Path.IsPathRooted(library));
        Assert.EndsWith("Icon Manager", library, StringComparison.Ordinal);
    }
}

public class LoggerTests
{
    [Fact]
    public void Logger_создаёт_файл_и_пишет_сообщения()
    {
        using var temp = new TempDirectory();
        var logPath = temp.Combine("logs", "app.log");
        var logger = new Logger(logPath);

        logger.Info("Привет");
        logger.Warn("Внимание");
        logger.Error("Сбой");
        logger.Error("Сбой с исключением", new InvalidOperationException("бум"));

        var text = File.ReadAllText(logPath, Encoding.UTF8);
        Assert.Contains("[INFO] Привет", text);
        Assert.Contains("[WARN] Внимание", text);
        Assert.Contains("[ERROR] Сбой", text);
        Assert.Contains("[ERROR] Сбой с исключением: InvalidOperationException: бум", text);
        Assert.Equal(4, text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void Logger_ротирует_большой_файл()
    {
        using var temp = new TempDirectory();
        var logPath = temp.Combine("app.log");
        var oldContent = new string('x', 2 * 1024 * 1024 + 100);
        File.WriteAllText(logPath, oldContent, Encoding.UTF8);
        var logger = new Logger(logPath);

        logger.Info("Новая строка");

        Assert.True(File.Exists(logPath + ".old"));
        Assert.Equal(oldContent, File.ReadAllText(logPath + ".old", Encoding.UTF8));
        var current = File.ReadAllText(logPath, Encoding.UTF8);
        Assert.Contains("[INFO] Новая строка", current);
        Assert.True(current.Length < 200);
    }
}

public class SettingsServiceTests
{
    [Fact]
    public void Load_без_файла_возвращает_значения_по_умолчанию()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(temp.Combine("appdata"));

        var settings = service.Load();

        Assert.Same(settings, service.Current);
        Assert.Equal(AppPaths.GetDefaultLibraryPath(), settings.LibraryPath);
        Assert.Equal(IconStyle.Tile, settings.DefaultStyle);
        Assert.Equal(DefaultColorMode.Brand, settings.DefaultColorMode);
        Assert.Equal(ColorHex.Default, settings.DefaultColorHex);
        Assert.True(settings.ContextMenuEnabled);
        Assert.Null(settings.SimpleIconsIndexSyncedAt);
        Assert.Equal(Path.Combine(temp.Root, "appdata", "settings.json"), service.SettingsFilePath);
        Assert.False(File.Exists(service.SettingsFilePath));
    }

    [Fact]
    public void Update_сохраняет_настройки_и_поднимает_событие()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(temp.Combine("appdata"));
        service.Load();
        var changed = new List<AppSettings>();
        service.Changed += changed.Add;

        var customLibrary = temp.Combine("Моя библиотека");
        var syncedAt = new DateTimeOffset(2026, 12, 15, 10, 30, 0, TimeSpan.FromHours(3));
        service.Update(s =>
        {
            s.LibraryPath = customLibrary;
            s.DefaultStyle = IconStyle.Glyph;
            s.DefaultColorMode = DefaultColorMode.Random;
            s.DefaultColorHex = "#ff5722";
            s.ContextMenuEnabled = false;
            s.SimpleIconsIndexSyncedAt = syncedAt;
        });

        Assert.Single(changed);
        Assert.Same(service.Current, changed[0]);

        var json = File.ReadAllText(service.SettingsFilePath, Encoding.UTF8);
        Assert.Contains("\"libraryPath\"", json);
        Assert.Contains("\"defaultStyle\": \"glyph\"", json);
        Assert.Contains("\"defaultColorMode\": \"random\"", json);
        Assert.Contains("\"defaultColorHex\": \"FF5722\"", json);
        Assert.Contains("\"contextMenuEnabled\": false", json);
        Assert.Contains("\"simpleIconsIndexSyncedAt\"", json);

        // Новый экземпляр читает сохранённые значения.
        var reloaded = new SettingsService(temp.Combine("appdata")).Load();
        Assert.Equal(customLibrary, reloaded.LibraryPath);
        Assert.Equal(IconStyle.Glyph, reloaded.DefaultStyle);
        Assert.Equal(DefaultColorMode.Random, reloaded.DefaultColorMode);
        Assert.Equal("FF5722", reloaded.DefaultColorHex);
        Assert.False(reloaded.ContextMenuEnabled);
        Assert.Equal(syncedAt, reloaded.SimpleIconsIndexSyncedAt);
    }

    [Fact]
    public void Load_при_повреждённом_файле_возвращает_значения_по_умолчанию()
    {
        using var temp = new TempDirectory();
        var dir = temp.Combine("appdata");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{ это не json", Encoding.UTF8);

        var settings = new SettingsService(dir).Load();

        Assert.Equal(AppPaths.GetDefaultLibraryPath(), settings.LibraryPath);
        Assert.Equal(IconStyle.Tile, settings.DefaultStyle);
        Assert.True(settings.ContextMenuEnabled);
    }

    [Fact]
    public void Load_нормализует_пустые_относительные_и_некорректные_значения()
    {
        using var temp = new TempDirectory();

        var dirEmpty = temp.Combine("empty");
        Directory.CreateDirectory(dirEmpty);
        File.WriteAllText(Path.Combine(dirEmpty, "settings.json"), "{\"libraryPath\": \"   \", \"defaultStyle\": 99}", Encoding.UTF8);
        var emptyLoaded = new SettingsService(dirEmpty).Load();
        Assert.Equal(AppPaths.GetDefaultLibraryPath(), emptyLoaded.LibraryPath);
        Assert.Equal(IconStyle.Tile, emptyLoaded.DefaultStyle);

        var dirRelative = temp.Combine("relative");
        Directory.CreateDirectory(dirRelative);
        File.WriteAllText(Path.Combine(dirRelative, "settings.json"), "{\"libraryPath\": \"icons-lib\", \"defaultStyle\": \"glyph\"}", Encoding.UTF8);
        var relativeLoaded = new SettingsService(dirRelative).Load();
        Assert.Equal(Path.GetFullPath("icons-lib"), relativeLoaded.LibraryPath);
        Assert.Equal(IconStyle.Glyph, relativeLoaded.DefaultStyle);

        var dirInvalid = temp.Combine("invalid");
        Directory.CreateDirectory(dirInvalid);
        File.WriteAllText(Path.Combine(dirInvalid, "settings.json"), "{\"libraryPath\": \"C:\\\\bad\\u0000path\"}", Encoding.UTF8);
        var invalidLoaded = new SettingsService(dirInvalid).Load();
        Assert.Equal(AppPaths.GetDefaultLibraryPath(), invalidLoaded.LibraryPath);

        var dirColor = temp.Combine("color");
        Directory.CreateDirectory(dirColor);
        File.WriteAllText(
            Path.Combine(dirColor, "settings.json"),
            "{\"defaultColorMode\": 99, \"defaultColorHex\": \"zzzzzz\"}",
            Encoding.UTF8);
        var colorLoaded = new SettingsService(dirColor).Load();
        Assert.Equal(DefaultColorMode.Brand, colorLoaded.DefaultColorMode);
        Assert.Equal(ColorHex.Default, colorLoaded.DefaultColorHex);
    }

    [Fact]
    public void Load_старый_файл_без_цвета_получает_режим_по_умолчанию()
    {
        using var temp = new TempDirectory();
        var dir = temp.Combine("legacy");
        Directory.CreateDirectory(dir);
        File.WriteAllText(
            Path.Combine(dir, "settings.json"),
            "{\"libraryPath\": \"C:\\\\Icons\", \"defaultStyle\": \"glyph\"}",
            Encoding.UTF8);

        var settings = new SettingsService(dir).Load();

        Assert.Equal(IconStyle.Glyph, settings.DefaultStyle);
        Assert.Equal(DefaultColorMode.Brand, settings.DefaultColorMode);
        Assert.Equal(ColorHex.Default, settings.DefaultColorHex);
    }

    [Fact]
    public void Update_с_пустым_путём_библиотеки_подставляет_путь_по_умолчанию()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(temp.Combine("appdata"));
        service.Load();

        service.Update(s => s.LibraryPath = "  ");

        Assert.Equal(AppPaths.GetDefaultLibraryPath(), service.Current.LibraryPath);
    }

    [Fact]
    public void ToggleFavorite_добавляет_в_начало_и_убирает_с_сохранением()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(temp.Combine("appdata"));
        service.Load();

        Assert.False(service.IsFavorite("si:github"));
        Assert.False(service.ToggleFavorite("   "));

        Assert.True(service.ToggleFavorite("si:github"));
        Assert.True(service.ToggleFavorite("lib:default/music.ico"));
        Assert.True(service.IsFavorite("SI:GITHUB"));
        Assert.True(service.IsFavorite("LIB:DEFAULT/MUSIC.ICO"));
        Assert.Equal(["lib:default/music.ico", "si:github"], service.Current.Favorites);

        Assert.False(service.ToggleFavorite("si:github"));
        Assert.False(service.IsFavorite("si:github"));
        Assert.Equal(["lib:default/music.ico"], service.Current.Favorites);

        var reloaded = new SettingsService(temp.Combine("appdata")).Load();
        Assert.Equal(["lib:default/music.ico"], reloaded.Favorites);
    }

    [Fact]
    public void Load_нормализует_избранное()
    {
        using var temp = new TempDirectory();
        var dir = temp.Combine("appdata");
        Directory.CreateDirectory(dir);
        File.WriteAllText(
            Path.Combine(dir, "settings.json"),
            "{\"favorites\": [\" si:github \", \"\", \"  \", \"SI:GITHUB\", \"lib:default/music.ico\"]}",
            Encoding.UTF8);

        var settings = new SettingsService(dir).Load();

        Assert.Equal(["si:github", "lib:default/music.ico"], settings.Favorites);
    }
}
