using IconManager.Core.Models;
using IconManager.Core.Services;
using Xunit;

namespace IconManager.Tests;

public class SuggestionEngineTests
{
    private readonly SuggestionEngine _engine = new(TestCatalog.Create());

    [Theory]
    [InlineData("Музыка", "lu:music")]
    [InlineData("Фото", "lu:image")]
    [InlineData("Файлы", "lu:files")]
    [InlineData("Мои документы", "lu:files")]
    [InlineData("Работа", "lu:briefcase")]
    [InlineData("Учёба", "lu:graduation-cap")]
    [InlineData("Игры", "lu:gamepad-2")]
    [InlineData("Кино", "lu:film")]
    [InlineData("Загрузки", "lu:download")]
    [InlineData("Архив", "lu:archive")]
    [InlineData("Исходники", "lu:code-xml")]
    [InlineData("Music", "lu:music")]
    [InlineData("Downloads", "lu:download")]
    public void Категории_и_синонимы_подбираются_по_русскому_и_английскому_имени(string folderName, string expectedKey)
    {
        var result = _engine.SuggestForName(folderName);
        Assert.NotNull(result.Icon);
        Assert.Equal(expectedKey, result.Icon.Key);
        Assert.True(result.Kind is SuggestionKind.CategoryHint or SuggestionKind.TokenMatch or SuggestionKind.ExactMatch, $"Неожиданный тип подбора: {result.Kind}");
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.True(result.HasIcon);
    }

    [Theory]
    [InlineData("Телега", "si:telegram", SuggestionKind.BrandHint)]
    [InlineData("Гитхаб", "si:github", SuggestionKind.BrandHint)]
    [InlineData("ГИТХАБ", "si:github", SuggestionKind.BrandHint)]
    [InlineData("ВКонтакте", "si:vk", SuggestionKind.BrandHint)]
    [InlineData("Спотифай", "si:spotify", SuggestionKind.BrandHint)]
    [InlineData("Ютуб", "si:youtube", SuggestionKind.BrandHint)]
    public void Бренды_на_русском_подбираются_по_подсказкам(string folderName, string expectedKey, SuggestionKind expectedKind)
    {
        var result = _engine.SuggestForName(folderName);
        Assert.NotNull(result.Icon);
        Assert.Equal(expectedKey, result.Icon.Key);
        Assert.Equal(expectedKind, result.Kind);
    }

    [Fact]
    public void Многословное_имя_с_брендом_даёт_бренд()
    {
        var result = _engine.SuggestForName("Мой GitHub проекты");
        Assert.NotNull(result.Icon);
        Assert.Equal("si:github", result.Icon.Key);
        Assert.Equal(SuggestionKind.BrandHint, result.Kind);
        Assert.Contains("GitHub", result.Reason);
    }

    [Fact]
    public void Имя_совпадающее_со_slug_бренда_даёт_точное_совпадение()
    {
        var result = _engine.SuggestForName("Telegram");
        Assert.NotNull(result.Icon);
        Assert.Equal("si:telegram", result.Icon.Key);
        Assert.Equal(SuggestionKind.ExactMatch, result.Kind);
    }

    [Fact]
    public void Бренд_без_иконки_в_индексе_использует_встроенную_запасную_иконку()
    {
        var photoshop = _engine.SuggestForName("Фотошоп");
        Assert.NotNull(photoshop.Icon);
        Assert.Equal("lu:palette", photoshop.Icon.Key);
        Assert.Equal(SuggestionKind.BrandFallback, photoshop.Kind);

        var visualStudio = _engine.SuggestForName("Visual Studio");
        Assert.NotNull(visualStudio.Icon);
        Assert.Equal("lu:code-xml", visualStudio.Icon.Key);
        Assert.Equal(SuggestionKind.BrandFallback, visualStudio.Kind);
    }

    [Fact]
    public void Точное_совпадение_slug_даёт_ExactMatch()
    {
        var result = _engine.SuggestForName("Rust");
        Assert.NotNull(result.Icon);
        Assert.Equal("si:rust", result.Icon.Key);
        Assert.Equal(SuggestionKind.ExactMatch, result.Kind);
        Assert.Contains("slug", result.Reason);
    }

    [Fact]
    public void Совпадение_по_слову_в_составе_имени()
    {
        var result = _engine.SuggestForName("Мой Rust");
        Assert.NotNull(result.Icon);
        Assert.Equal("si:rust", result.Icon.Key);
        Assert.Equal(SuggestionKind.TokenMatch, result.Kind);
        Assert.Contains("Rust", result.Reason);
    }

    [Fact]
    public void Имя_с_годом_всё_равно_подбирается()
    {
        var result = _engine.SuggestForName("Музыка 2024");
        Assert.NotNull(result.Icon);
        Assert.Equal("lu:music", result.Icon.Key);
    }

    [Fact]
    public void Опечатка_даёт_нечёткое_предложение()
    {
        var result = _engine.SuggestForName("Kubernets");
        Assert.NotNull(result.Icon);
        Assert.Equal("si:kubernetes", result.Icon.Key);
        Assert.Equal(SuggestionKind.Fuzzy, result.Kind);
        Assert.Contains("похоже", result.Reason);
    }

    [Fact]
    public void Расширения_файлов_учитываются_как_сигнал()
    {
        var signals = new FolderSignals(new Dictionary<string, int> { [".cs"] = 2 }, HasGitFolder: false);
        var result = _engine.SuggestForName("Zzzz", signals);
        Assert.NotNull(result.Icon);
        Assert.Equal("si:dotnet", result.Icon.Key);
        Assert.Equal(SuggestionKind.Extension, result.Kind);
        Assert.Contains(".cs", result.Reason);
    }

    [Fact]
    public void Расширение_без_SimpleIcons_использует_встроенную_иконку()
    {
        var signals = new FolderSignals(new Dictionary<string, int> { [".mp3"] = 10 }, HasGitFolder: false);
        var result = _engine.SuggestForName("Zzzz", signals);
        Assert.NotNull(result.Icon);
        Assert.Equal("lu:music", result.Icon.Key);
        Assert.Equal(SuggestionKind.Extension, result.Kind);
        Assert.Contains(".mp3", result.Reason);
    }

    [Fact]
    public void Папка_git_даёт_подсказку_по_репозиторию()
    {
        var signals = new FolderSignals(new Dictionary<string, int>(), HasGitFolder: true);
        var result = _engine.SuggestForName("Zzzz", signals);
        Assert.NotNull(result.Icon);
        Assert.Equal("si:git", result.Icon.Key);
        Assert.Equal(SuggestionKind.Extension, result.Kind);
        Assert.Contains(".git", result.Reason);
    }

    [Fact]
    public void Имя_папки_важнее_сигналов_содержимого()
    {
        var signals = new FolderSignals(new Dictionary<string, int> { [".cs"] = 5 }, HasGitFolder: true);
        var result = _engine.SuggestForName("Музыка", signals);
        Assert.NotNull(result.Icon);
        Assert.Equal("lu:music", result.Icon.Key);
    }

    [Fact]
    public void Без_совпадений_возвращается_общая_иконка_папки()
    {
        var result = _engine.SuggestForName("Zzzz");
        Assert.NotNull(result.Icon);
        Assert.Equal("lu:folder", result.Icon.Key);
        Assert.Equal(SuggestionKind.Generic, result.Kind);
        Assert.True(result.HasIcon);
    }

    [Fact]
    public void Без_общей_иконки_возвращается_None()
    {
        var engine = new SuggestionEngine([TestCatalog.SimpleIcon("rust", "Rust", "000000")]);
        var result = engine.SuggestForName("Zzzz");
        Assert.Null(result.Icon);
        Assert.Equal(SuggestionKind.None, result.Kind);
        Assert.False(result.HasIcon);
    }

    [Fact]
    public void EXE_внутри_папки_приоритетнее_имени()
    {
        var exe = @"C:\Apps\MyApp\MyApp.exe";
        var signals = new FolderSignals(
            new Dictionary<string, int> { [".exe"] = 1 },
            HasGitFolder: false,
            Executables: [exe]);

        var result = _engine.SuggestForName("Музыка", signals);
        Assert.Null(result.Icon);
        Assert.Equal(SuggestionKind.Executable, result.Kind);
        Assert.Equal(exe, result.ExecutablePath);
        Assert.Equal(0, result.ExecutableIconIndex);
        Assert.True(result.HasIcon);
        Assert.Contains("MyApp.exe", result.Reason);
    }

    [Fact]
    public void Suggest_извлекает_имя_папки_из_пути()
    {
        var result = _engine.Suggest(@"C:\Users\tester\Music\");
        Assert.NotNull(result.Icon);
        Assert.Equal("lu:music", result.Icon.Key);
    }

    [Theory]
    [InlineData(@"C:\Users\tester\Music\", "Music")]
    [InlineData(@"C:\Users\tester\Music", "Music")]
    [InlineData("Music", "Music")]
    [InlineData("", "")]
    public void GetFolderDisplayName_возвращает_последний_сегмент(string path, string expected) =>
        Assert.Equal(expected, SuggestionEngine.GetFolderDisplayName(path));

    [Fact]
    public void Каталог_без_дубликатов_не_ломает_движок()
    {
        var rust = TestCatalog.SimpleIcon("rust", "Rust", "000000");
        var engine = new SuggestionEngine([rust, rust, rust]);
        Assert.Single(engine.Icons);
        var result = engine.SuggestForName("Rust");
        Assert.NotNull(result.Icon);
        Assert.Equal("si:rust", result.Icon.Key);
    }

    [Fact]
    public void FolderSignalScanner_находит_exe_и_отфильтровывает_установщики()
    {
        using var temp = new TempDirectory();
        var folder = temp.CreateDirectory("MyApp");
        temp.CreateFile("MyApp/MyApp.exe", "MZ");
        temp.CreateFile("MyApp/unins000.exe", "MZ");
        temp.CreateFile("MyApp/setup.exe", "MZ");
        temp.CreateFile("MyApp/Updater.exe", "MZ");
        temp.CreateFile("MyApp/notes.txt", "text");
        temp.CreateDirectory("MyApp", ".git");

        var signals = FolderSignalScanner.Scan(folder);

        Assert.True(signals.HasExecutable);
        Assert.Single(signals.ExecutableFiles);
        Assert.EndsWith("MyApp.exe", signals.ExecutableFiles[0], StringComparison.OrdinalIgnoreCase);
        Assert.True(signals.HasGitFolder);
        Assert.True(signals.Extensions.ContainsKey(".exe"));
        Assert.True(signals.Extensions.ContainsKey(".txt"));
    }

    [Fact]
    public void FolderSignalScanner_ставит_похожий_на_папку_exe_первым()
    {
        using var temp = new TempDirectory();
        var folder = temp.CreateDirectory("SuperTool");
        temp.CreateFile("SuperTool/a.exe", "MZ");
        temp.CreateFile("SuperTool/SuperTool.exe", "MZ");

        var signals = FolderSignalScanner.Scan(folder);

        Assert.Equal(2, signals.ExecutableFiles.Count);
        Assert.EndsWith("SuperTool.exe", signals.ExecutableFiles[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FolderSignalScanner_на_несуществующей_папке_возвращает_пустые_сигналы()
    {
        var signals = FolderSignalScanner.Scan(Path.Combine(Path.GetTempPath(), "IconManagerTests", Guid.NewGuid().ToString("N")));

        Assert.False(signals.HasExecutable);
        Assert.False(signals.HasGitFolder);
        Assert.Empty(signals.Extensions);
    }
}
