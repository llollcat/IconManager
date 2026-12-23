using System.Text;
using IconManager.Windows;
using Xunit;

namespace IconManager.Tests;

public class FolderIconServiceTests
{
    private static string CreateFakeIco(TempDirectory temp, string relativePath = "icons\\test.ico")
    {
        var path = Path.Combine([temp.Root, .. relativePath.Split('\\')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [0, 0, 1, 0, 1, 0, 16, 16, 0, 0, 1, 0, 32, 0, 0, 0, 0, 0, 0, 0, 22, 0, 0, 0]);
        return path;
    }

    [Fact]
    public void ApplyIcon_создаёт_Unicode_desktop_ini_и_выставляет_атрибуты()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp);
        var folder = temp.CreateDirectory("Музыка");

        service.ApplyIcon(folder, ico);

        var ini = Path.Combine(folder, "desktop.ini");
        Assert.True(File.Exists(ini));
        var bytes = File.ReadAllBytes(ini);
        Assert.True(bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE, "desktop.ini должен быть в UTF-16 LE с BOM.");

        var iniAttributes = File.GetAttributes(ini);
        Assert.True((iniAttributes & FileAttributes.Hidden) != 0);
        Assert.True((iniAttributes & FileAttributes.System) != 0);
        Assert.Equal(0, (int)(iniAttributes & FileAttributes.ReadOnly));

        var folderAttributes = File.GetAttributes(folder);
        Assert.True((folderAttributes & FileAttributes.ReadOnly) != 0);

        var text = File.ReadAllText(ini, Encoding.Unicode);
        Assert.Contains("[.ShellClassInfo]", text);
        Assert.Contains($"IconResource={ico},0", text);
        Assert.DoesNotContain("IconFile=", text);
        Assert.DoesNotContain("IconIndex=", text);

        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(ico, current.Path);
        Assert.Equal(0, current.Index);
        Assert.Equal($"{ico},0", current.Raw);
    }

    [Fact]
    public void ApplyIcon_портативная_копирует_иконку_в_папку_и_пишет_относительный_путь()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp);
        var folder = temp.CreateDirectory("FlashFolder");

        service.ApplyIcon(folder, ico, index: 0, portable: true);

        var portable = Path.Combine(folder, PortableIcons.FolderIconFileName);
        Assert.True(File.Exists(portable));
        Assert.Equal(File.ReadAllBytes(ico), File.ReadAllBytes(portable));
        var attributes = File.GetAttributes(portable);
        Assert.True((attributes & FileAttributes.Hidden) != 0);
        Assert.True((attributes & FileAttributes.System) != 0);

        var text = File.ReadAllText(Path.Combine(folder, "desktop.ini"), Encoding.Unicode);
        Assert.Contains($"IconResource={PortableIcons.FolderIconFileName},0", text);
        Assert.DoesNotContain(ico, text);

        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(PortableIcons.FolderIconFileName, current.Path);
        Assert.False(Path.IsPathRooted(current.Path));

        // Портативная иконка лежит в самой папке — починка после переноса библиотеки её не трогает.
        var repair = service.RepairFolder(folder, @"C:\old", @"C:\new", @"C:\new\icons");
        Assert.Equal(RepairOutcome.Unchanged, repair.Outcome);

        var removed = service.RemoveIcon(folder);
        Assert.True(removed.HadIcon);
        Assert.False(File.Exists(portable));
        Assert.False(File.Exists(Path.Combine(folder, "desktop.ini")));
    }

    [Fact]
    public void ApplyIcon_замена_портативной_на_обычную_удаляет_служебный_файл()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp);
        var folder = temp.CreateDirectory("Switch");
        service.ApplyIcon(folder, ico, portable: true);
        var portable = Path.Combine(folder, PortableIcons.FolderIconFileName);
        Assert.True(File.Exists(portable));

        service.ApplyIcon(folder, ico, portable: false);

        Assert.False(File.Exists(portable));
        var text = File.ReadAllText(Path.Combine(folder, "desktop.ini"), Encoding.Unicode);
        Assert.Contains($"IconResource={ico},0", text);
        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(ico, current.Path);
    }

    [Fact]
    public void ApplyIcon_поддерживает_кириллицу_и_запятые_в_пути()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp, "Библиотека иконок\\моя, иконка.ico");
        var folder = temp.CreateDirectory("Папка, с запятой и кириллицей");

        service.ApplyIcon(folder, ico, index: 2);

        var text = File.ReadAllText(Path.Combine(folder, "desktop.ini"), Encoding.Unicode);
        Assert.Contains($"IconResource={ico},2", text);

        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(ico, current.Path);
        Assert.Equal(2, current.Index);
    }

    [Fact]
    public void ApplyIcon_сохраняет_чужие_ключи_и_секции_и_удаляет_устаревшие_ключи()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp);
        var folder = temp.CreateDirectory("Docs");
        var ini = Path.Combine(folder, "desktop.ini");
        File.WriteAllText(
            ini,
            "[.ShellClassInfo]\r\nIconFile=old.ico\r\nIconIndex=3\r\nLocalizedResourceName=@%SystemRoot%\\system32\\shell32.dll,-21770\r\n[ViewState]\r\nMode=4\r\nVid={123}\r\n",
            new UTF8Encoding(false));

        service.ApplyIcon(folder, ico, index: 1);

        var text = File.ReadAllText(ini, Encoding.Unicode);
        Assert.Contains($"IconResource={ico},1", text);
        Assert.Contains("LocalizedResourceName=@%SystemRoot%\\system32\\shell32.dll,-21770", text);
        Assert.Contains("[ViewState]", text);
        Assert.Contains("Mode=4", text);
        Assert.Contains("Vid={123}", text);
        Assert.DoesNotContain("IconFile=", text);
        Assert.DoesNotContain("IconIndex=", text);
    }

    [Fact]
    public void ApplyIcon_корректно_обрабатывает_desktop_ini_в_UTF8_с_BOM()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp);
        var folder = temp.CreateDirectory("Utf8Bom");
        var ini = Path.Combine(folder, "desktop.ini");

        // Encoding.UTF8 в .NET записывает BOM.
        File.WriteAllText(ini, "[.ShellClassInfo]\r\nLocalizedResourceName=Моя папка\r\n[ViewState]\r\nMode=4\r\n", Encoding.UTF8);
        Assert.Equal(0xEF, File.ReadAllBytes(ini)[0]);

        service.ApplyIcon(folder, ico);

        var text = File.ReadAllText(ini, Encoding.Unicode);
        Assert.Contains($"IconResource={ico},0", text);
        Assert.Contains("LocalizedResourceName=Моя папка", text);
        Assert.Contains("Mode=4", text);
        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(ico, current.Path);
    }

    [Fact]
    public void RemoveIcon_сохраняет_чужие_данные_из_desktop_ini_в_UTF8_с_BOM()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var folder = temp.CreateDirectory("Utf8BomForeign");
        var ini = Path.Combine(folder, "desktop.ini");
        File.WriteAllText(ini, "[.ShellClassInfo]\r\nLocalizedResourceName=Чужие данные\r\n", Encoding.UTF8);

        var result = service.RemoveIcon(folder);

        Assert.False(result.HadIcon);
        Assert.False(result.IniDeleted);
        Assert.True(File.Exists(ini));
        var text = File.ReadAllText(ini, Encoding.Unicode);
        Assert.Contains("LocalizedResourceName=Чужие данные", text);
    }

    [Fact]
    public void TryGetCurrentIcon_читает_desktop_ini_в_UTF8_с_BOM()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var folder = temp.CreateDirectory("Utf8BomIcon");
        File.WriteAllText(
            Path.Combine(folder, "desktop.ini"),
            "[.ShellClassInfo]\r\nIconResource=C:\\icons\\Моя иконка.ico,0\r\n",
            Encoding.UTF8);

        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(@"C:\icons\Моя иконка.ico", current.Path);
        Assert.Equal(0, current.Index);
    }

    [Fact]
    public void ApplyIcon_перезаписывает_существующий_desktop_ini_с_атрибутом_ReadOnly()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico1 = CreateFakeIco(temp, "icons\\one.ico");
        var ico2 = CreateFakeIco(temp, "icons\\two.ico");
        var folder = temp.CreateDirectory("Work");
        var ini = Path.Combine(folder, "desktop.ini");

        service.ApplyIcon(folder, ico1);
        File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReadOnly);

        service.ApplyIcon(folder, ico2, index: 0);

        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(ico2, current.Path);
        var attributes = File.GetAttributes(ini);
        Assert.Equal(0, (int)(attributes & FileAttributes.ReadOnly));
    }

    [Fact]
    public void ApplyIcon_повторное_применение_обновляет_иконку_и_уведомляет_оболочку()
    {
        using var temp = new TempDirectory();
        var notifications = new List<string>();
        var service = new FolderIconService(notifyFolderIconChanged: notifications.Add);
        var ico1 = CreateFakeIco(temp, "icons\\one.ico");
        var ico2 = CreateFakeIco(temp, "icons\\two.ico");
        var folder = temp.CreateDirectory("Repeat");

        service.ApplyIcon(folder, ico1);
        service.ApplyIcon(folder, ico2);

        Assert.Equal([folder, folder], notifications);
        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(ico2, current.Path);

        var removed = service.RemoveIcon(folder);
        Assert.True(removed.HadIcon);
        Assert.Equal([folder, folder, folder], notifications);
    }

    [Fact]
    public void ApplyIcon_ошибки_для_запрещённых_и_несуществующих_папок_и_файлов()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp);
        var folder = temp.CreateDirectory("Folder");

        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        var rootEx = Assert.Throws<FolderIconException>(() => service.ApplyIcon(root, ico));
        Assert.Contains("Корень диска", rootEx.Message);

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var windowsEx = Assert.Throws<FolderIconException>(() => service.ApplyIcon(windows, ico));
        Assert.Contains("защищены", windowsEx.Message);

        var missingFolder = Assert.Throws<FolderIconException>(() => service.ApplyIcon(temp.Combine("missing"), ico));
        Assert.Contains("не найдена", missingFolder.Message);

        var missingIco = Assert.Throws<FolderIconException>(() => service.ApplyIcon(folder, temp.Combine("missing.ico")));
        Assert.Contains("не найден", missingIco.Message);
        Assert.False(File.Exists(Path.Combine(folder, "desktop.ini")));
    }

    [Fact]
    public void RemoveIcon_возвращает_стандартную_иконку_и_удаляет_пустой_desktop_ini()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp);
        var folder = temp.CreateDirectory("Music");

        service.ApplyIcon(folder, ico);
        var result = service.RemoveIcon(folder);

        Assert.True(result.HadIcon);
        Assert.True(result.IniDeleted);
        Assert.False(File.Exists(Path.Combine(folder, "desktop.ini")));
        Assert.Equal(0, (int)(File.GetAttributes(folder) & FileAttributes.ReadOnly));
        Assert.False(service.TryGetCurrentIcon(folder, out _));
    }

    [Fact]
    public void RemoveIcon_сохраняет_desktop_ini_с_чужими_данными()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var ico = CreateFakeIco(temp);
        var folder = temp.CreateDirectory("Docs");
        var ini = Path.Combine(folder, "desktop.ini");
        File.WriteAllText(ini, "[.ShellClassInfo]\r\nLocalizedResourceName=Docs\r\n[ViewState]\r\nMode=4\r\n", Encoding.UTF8);

        service.ApplyIcon(folder, ico);
        var result = service.RemoveIcon(folder);

        Assert.True(result.HadIcon);
        Assert.False(result.IniDeleted);
        Assert.True(File.Exists(ini));

        var attributes = File.GetAttributes(ini);
        Assert.True((attributes & FileAttributes.Hidden) != 0);
        Assert.True((attributes & FileAttributes.System) != 0);

        var text = File.ReadAllText(ini, Encoding.Unicode);
        Assert.DoesNotContain("IconResource=", text);
        Assert.DoesNotContain("IconFile=", text);
        Assert.DoesNotContain("IconIndex=", text);
        Assert.Contains("LocalizedResourceName=Docs", text);
        Assert.Contains("[ViewState]", text);
        Assert.Contains("Mode=4", text);
        Assert.False(service.TryGetCurrentIcon(folder, out _));
    }

    [Fact]
    public void RemoveIcon_без_иконки_ничего_не_делает()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var folder = temp.CreateDirectory("Empty");

        var result = service.RemoveIcon(folder);
        Assert.False(result.HadIcon);
        Assert.False(result.IniDeleted);
        Assert.False(File.Exists(Path.Combine(folder, "desktop.ini")));

        var missing = service.RemoveIcon(temp.Combine("no-such-folder"));
        Assert.False(missing.HadIcon);
        Assert.False(missing.IniDeleted);

        // desktop.ini только с чужими данными не удаляется.
        File.WriteAllText(Path.Combine(folder, "desktop.ini"), "[.ShellClassInfo]\r\nLocalizedResourceName=Empty\r\n", Encoding.UTF8);
        var foreign = service.RemoveIcon(folder);
        Assert.False(foreign.HadIcon);
        Assert.False(foreign.IniDeleted);
        Assert.True(File.Exists(Path.Combine(folder, "desktop.ini")));
    }

    [Fact]
    public void RemoveIcon_запрещённая_и_несуществующая_папка()
    {
        var service = new FolderIconService();
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;

        var result = service.RemoveIcon(root);
        Assert.False(result.HadIcon);
        Assert.False(result.IniDeleted);
        Assert.Throws<FolderIconException>(() => service.RemoveIcon(root, throwOnGuardError: true));
        Assert.Throws<FolderIconException>(() => service.RemoveIcon(Path.Combine(root, "no-such-folder"), throwOnGuardError: true));
    }

    [Fact]
    public void RemoveIcon_удаляет_устаревшие_ключи_IconFile_IconIndex()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var folder = temp.CreateDirectory("Legacy");
        var ini = Path.Combine(folder, "desktop.ini");
        File.WriteAllText(ini, "[.ShellClassInfo]\r\nIconFile=C:\\old\\legacy.ico\r\nIconIndex=2\r\n", new UTF8Encoding(false));

        var result = service.RemoveIcon(folder);

        Assert.True(result.HadIcon);
        Assert.True(result.IniDeleted);
        Assert.False(File.Exists(ini));
    }

    [Fact]
    public void TryGetCurrentIcon_читает_устаревший_формат_IconFile_IconIndex()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var folder = temp.CreateDirectory("Legacy");
        File.WriteAllText(
            Path.Combine(folder, "desktop.ini"),
            "[.ShellClassInfo]\r\nIconFile=\"C:\\my icons\\legacy.ico\"\r\nIconIndex=-1\r\n",
            new UTF8Encoding(false));

        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(@"C:\my icons\legacy.ico", current.Path);
        Assert.Equal(-1, current.Index);
        Assert.Equal(@"C:\my icons\legacy.ico,-1", current.Raw);
    }

    [Fact]
    public void TryGetCurrentIcon_возвращает_false_без_иконки()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var folder = temp.CreateDirectory("Plain");

        Assert.False(service.TryGetCurrentIcon(folder, out _));
        Assert.False(service.TryGetCurrentIcon(temp.Combine("missing"), out _));

        File.WriteAllText(Path.Combine(folder, "desktop.ini"), "[.ShellClassInfo]\r\nLocalizedResourceName=Plain\r\n", Encoding.UTF8);
        Assert.False(service.TryGetCurrentIcon(folder, out _));
    }

    [Fact]
    public void RepairFolder_обновляет_путь_после_переноса_библиотеки()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var oldRoot = temp.Combine("old-lib");
        var newRoot = temp.Combine("new-lib");
        var icoRel = Path.Combine("icons", "si-github-tile.ico");
        var oldIco = Path.Combine(oldRoot, icoRel);
        Directory.CreateDirectory(Path.GetDirectoryName(oldIco)!);
        File.WriteAllBytes(oldIco, [1, 2, 3]);

        var folder = temp.CreateDirectory("GitHub");
        service.ApplyIcon(folder, oldIco, index: 2);

        // Перенос библиотеки: файл переехал, старая папка удалена.
        Directory.CreateDirectory(Path.Combine(newRoot, "icons"));
        var newIco = Path.Combine(newRoot, icoRel);
        File.Move(oldIco, newIco);
        Directory.Delete(oldRoot, recursive: true);

        var result = service.RepairFolder(folder, oldRoot, newRoot, Path.Combine(newRoot, "icons"));

        Assert.Equal(RepairOutcome.Repaired, result.Outcome);
        Assert.Equal(folder, result.FolderPath);
        Assert.Contains("→", result.Message);
        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(newIco, current.Path);
        Assert.Equal(2, current.Index);
        Assert.True((File.GetAttributes(folder) & FileAttributes.ReadOnly) != 0);

        // Повторная починка уже ничего не меняет.
        var again = service.RepairFolder(folder, oldRoot, newRoot, Path.Combine(newRoot, "icons"));
        Assert.Equal(RepairOutcome.Unchanged, again.Outcome);
        Assert.Contains("актуален", again.Message);
    }

    [Fact]
    public void RepairFolder_без_иконки_возвращает_NoIcon()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var noIni = temp.CreateDirectory("NoIni");
        var foreign = temp.CreateDirectory("Foreign");
        File.WriteAllText(Path.Combine(foreign, "desktop.ini"), "[.ShellClassInfo]\r\nLocalizedResourceName=Foreign\r\n", Encoding.UTF8);

        var result = service.RepairFolder(noIni, temp.Combine("old"), temp.Combine("new"), temp.Combine("new", "icons"));

        Assert.Equal(RepairOutcome.NoIcon, result.Outcome);
        Assert.Equal(RepairOutcome.NoIcon, service.RepairFolder(foreign, temp.Combine("old"), temp.Combine("new"), temp.Combine("new", "icons")).Outcome);
    }

    [Fact]
    public void RepairFolder_находит_файл_по_имени_если_старый_путь_недоступен()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var oldRoot = temp.Combine("old-lib");
        var oldIco = Path.Combine(oldRoot, "icons", "si-github-tile.ico");
        Directory.CreateDirectory(Path.GetDirectoryName(oldIco)!);
        File.WriteAllBytes(oldIco, [1, 2, 3]);
        var folder = temp.CreateDirectory("Repo");
        service.ApplyIcon(folder, oldIco);

        // Старая папка исчезла, файл есть в новой библиотеке (старый корень неизвестен).
        Directory.Delete(oldRoot, recursive: true);
        var newRoot = temp.Combine("new-lib");
        var newIco = CreateFakeIco(temp, "new-lib\\icons\\si-github-tile.ico");

        var result = service.RepairFolder(folder, oldLibraryRoot: null, newRoot, Path.GetDirectoryName(newIco)!);

        Assert.Equal(RepairOutcome.Repaired, result.Outcome);
        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(newIco, current.Path);
        Assert.Equal(0, current.Index);
    }

    [Fact]
    public void RepairFolder_сообщает_об_отсутствующем_файле_иконки()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var oldRoot = temp.Combine("gone-lib");
        var oldIco = Path.Combine(oldRoot, "icons", "gone.ico");
        Directory.CreateDirectory(Path.GetDirectoryName(oldIco)!);
        File.WriteAllBytes(oldIco, [1, 2, 3]);
        var folder = temp.CreateDirectory("Broken");
        service.ApplyIcon(folder, oldIco);
        Directory.Delete(oldRoot, recursive: true);

        var result = service.RepairFolder(folder, oldRoot, temp.Combine("new-lib"), temp.Combine("new-lib", "icons"));

        Assert.Equal(RepairOutcome.MissingTarget, result.Outcome);
        Assert.Contains("не найден", result.Message);
        Assert.True(service.TryGetCurrentIcon(folder, out var current));
        Assert.Equal(oldIco, current.Path);
    }

    [Fact]
    public void RepairTree_обходит_дерево_и_исправляет_устаревшие_пути()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var oldRoot = temp.Combine("old-lib");
        var newRoot = temp.Combine("new-lib");
        var newIcons = Path.Combine(newRoot, "icons");
        var oldIco = Path.Combine(oldRoot, "icons", "si-github-tile.ico");
        var brokenIco = Path.Combine(oldRoot, "icons", "broken.ico");
        var newIco = Path.Combine(newRoot, "icons", "lu-music-tile.ico");
        Directory.CreateDirectory(Path.GetDirectoryName(oldIco)!);
        Directory.CreateDirectory(newIcons);
        File.WriteAllBytes(oldIco, [1, 2, 3]);
        File.WriteAllBytes(brokenIco, [7, 8, 9]);
        File.WriteAllBytes(newIco, [4, 5, 6]);

        var root = temp.CreateDirectory("Tree");
        var a = temp.CreateDirectory("Tree", "A");
        service.ApplyIcon(a, oldIco);
        var b = temp.CreateDirectory("Tree", "B");
        service.ApplyIcon(b, newIco);
        var c = temp.CreateDirectory("Tree", "C");
        service.ApplyIcon(c, brokenIco);
        temp.CreateDirectory("Tree", "D", "Nested");
        var e = temp.CreateDirectory("Tree", "E");
        File.WriteAllText(Path.Combine(e, "desktop.ini"), "[.ShellClassInfo]\r\nLocalizedResourceName=E\r\n", Encoding.UTF8);

        // Библиотека перенесена: si-github-tile.ico оказался в новой, broken.ico потерян, старый корень удалён.
        var movedOldIco = Path.Combine(newIcons, "si-github-tile.ico");
        File.Copy(oldIco, movedOldIco, overwrite: true);
        Directory.Delete(oldRoot, recursive: true);

        var progress = new List<RepairProgress>();
        var report = service.RepairTree(root, oldRoot, newRoot, newIcons, new SynchronousProgress<RepairProgress>(progress.Add));

        Assert.Equal(7, report.Visited);   // root, A, B, C, D, D\Nested, E
        Assert.Equal(4, report.WithIni);   // A, B, C, E
        Assert.Equal(1, report.Repaired);  // A
        Assert.Equal(1, report.Unchanged); // B
        Assert.Equal(1, report.Missing);   // C
        Assert.Equal(0, report.Errors);
        Assert.Equal(2, report.Details.Count);
        Assert.Contains(report.Details, d => d.StartsWith("Исправлено:", StringComparison.Ordinal) && d.Contains(a));
        Assert.Contains(report.Details, d => d.StartsWith("Не найден файл:", StringComparison.Ordinal) && d.Contains(c));

        Assert.NotEmpty(progress);
        Assert.Equal(report.Visited, progress[^1].Visited);
        Assert.Equal(report.Repaired, progress[^1].Repaired);

        Assert.True(service.TryGetCurrentIcon(a, out var fixedA));
        Assert.Equal(movedOldIco, fixedA.Path);
        Assert.True(service.TryGetCurrentIcon(b, out var unchangedB));
        Assert.Equal(newIco, unchangedB.Path);
        Assert.True(service.TryGetCurrentIcon(c, out var brokenC));
        Assert.Equal(brokenIco, brokenC.Path);
        Assert.False(service.TryGetCurrentIcon(e, out _));
    }

    [Fact]
    public void RepairTree_пустая_и_несуществующая_папка_и_отмена()
    {
        using var temp = new TempDirectory();
        var service = new FolderIconService();
        var empty = temp.CreateDirectory("Empty");

        var report = service.RepairTree(empty, null, temp.Combine("new"), temp.Combine("new", "icons"));
        Assert.Equal(1, report.Visited);
        Assert.Equal(0, report.WithIni);
        Assert.Empty(report.Details);

        var ex = Assert.Throws<FolderIconException>(() => service.RepairTree(temp.Combine("missing"), null, temp.Combine("new"), temp.Combine("new", "icons")));
        Assert.Contains("не найдена", ex.Message);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => service.RepairTree(empty, null, temp.Combine("new"), temp.Combine("new", "icons"), cancellationToken: cts.Token));
    }
}
