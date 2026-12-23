using IconManager.Windows;
using Microsoft.Win32;
using Xunit;

namespace IconManager.Tests;

public class ContextMenuServiceTests
{
    [Fact]
    public void BuildCommand_формирует_команду_с_кавычками() =>
        Assert.Equal(
            "\"C:\\Apps\\Icon Manager\\IconManager.exe\" --context-menu \"%1\"",
            ContextMenuService.BuildCommand(@"C:\Apps\Icon Manager\IconManager.exe"));

    [Fact]
    public void Register_записывает_значения_verb_и_команду()
    {
        using var key = new TestRegistryKey();
        var service = new ContextMenuService(key.VerbKeyPath);
        const string exe = @"C:\Apps\Icon Manager\IconManager.exe";

        Assert.False(service.IsRegistered());
        Assert.Null(service.GetRegisteredCommand());

        service.Register(exe);

        Assert.True(service.IsRegistered());
        Assert.True(service.IsRegistered(exe));
        Assert.False(service.IsRegistered(@"C:\Other\IconManager.exe"));
        Assert.Equal(ContextMenuService.BuildCommand(exe), service.GetRegisteredCommand());

        using var verb = Registry.CurrentUser.OpenSubKey(key.VerbKeyPath)!;
        Assert.Equal("Изменить иконки…", ContextMenuService.MenuText);
        Assert.Equal(ContextMenuService.MenuText, verb.GetValue(null));
        Assert.Equal(ContextMenuService.MenuText, verb.GetValue("MUIVerb"));
        Assert.Equal("Player", verb.GetValue("MultiSelectModel"));
        Assert.Equal($"\"{exe}\",0", verb.GetValue("Icon"));
        Assert.Equal(RegistryValueKind.String, verb.GetValueKind(null));
        Assert.Equal(RegistryValueKind.String, verb.GetValueKind("MultiSelectModel"));
        Assert.Equal(RegistryValueKind.String, verb.GetValueKind("Icon"));

        using var command = verb.OpenSubKey("command")!;
        Assert.Equal("\"C:\\Apps\\Icon Manager\\IconManager.exe\" --context-menu \"%1\"", command.GetValue(null));
        Assert.Equal(RegistryValueKind.String, command.GetValueKind(null));
    }

    [Fact]
    public void Register_использует_Directory_и_убирает_старый_ключ_Folder()
    {
        Assert.Equal(@"Software\Classes\Directory\shell\IconManager.ChangeIcon", ContextMenuService.DefaultVerbKeyPath);

        using var key = new TestRegistryKey();
        using var legacy = new TestRegistryKey();
        var service = new ContextMenuService(
            key.VerbKeyPath,
            shortcutVerbKeyPath: key.ShortcutVerbKeyPath,
            legacyVerbKeyPath: legacy.VerbKeyPath);
        const string exe = @"C:\Apps\IconManager.exe";

        service.Register(exe);
        Assert.True(service.IsRegistered(exe));

        // Старый ключ Folder\shell (показывал пункт у Корзины) требует перерегистрации и удаляется.
        using (var oldVerb = Registry.CurrentUser.CreateSubKey(legacy.VerbKeyPath)!)
        {
            oldVerb.SetValue(null, ContextMenuService.MenuText);
        }

        Assert.False(service.IsRegistered(exe));
        service.Register(exe);
        Assert.Null(Registry.CurrentUser.OpenSubKey(legacy.VerbKeyPath));
        Assert.True(service.IsRegistered(exe));

        // Unregister тоже чистит оставшийся старый ключ.
        using (var oldVerb = Registry.CurrentUser.CreateSubKey(legacy.VerbKeyPath)!)
        {
            oldVerb.SetValue(null, ContextMenuService.MenuText);
        }

        service.Unregister();
        Assert.Null(Registry.CurrentUser.OpenSubKey(legacy.VerbKeyPath));
        Assert.False(service.IsRegistered());
    }

    [Fact]
    public void Register_регистрирует_пункт_меню_и_для_ярлыков()
    {
        using var key = new TestRegistryKey();
        var service = new ContextMenuService(key.VerbKeyPath, shortcutVerbKeyPath: key.ShortcutVerbKeyPath);
        const string exe = @"C:\Apps\Icon Manager\IconManager.exe";

        Assert.False(service.IsRegistered());
        Assert.Equal(key.VerbKeyPath, service.VerbKeyPath);
        Assert.Equal(key.ShortcutVerbKeyPath, service.ShortcutVerbKeyPath);

        service.Register(exe);

        Assert.True(service.IsRegistered());
        Assert.True(service.IsRegistered(exe));
        Assert.False(service.IsRegistered(@"C:\Other\IconManager.exe"));

        foreach (var path in new[] { key.VerbKeyPath, key.ShortcutVerbKeyPath })
        {
            using var verb = Registry.CurrentUser.OpenSubKey(path)!;
            Assert.Equal(ContextMenuService.MenuText, verb.GetValue("MUIVerb"));
            Assert.Equal("Player", verb.GetValue("MultiSelectModel"));
            using var command = verb.OpenSubKey("command")!;
            Assert.Equal(ContextMenuService.BuildCommand(exe), command.GetValue(null));
        }

        // Если удалить только ключ ярлыков, пункт считается незарегистрированным.
        Registry.CurrentUser.DeleteSubKeyTree(key.ShortcutVerbKeyPath, throwOnMissingSubKey: false);
        Assert.False(service.IsRegistered());
        Assert.False(service.IsRegistered(exe));

        service.Register(exe);
        service.Unregister();
        Assert.False(service.IsRegistered());
        Assert.Null(Registry.CurrentUser.OpenSubKey(key.VerbKeyPath));
        Assert.Null(Registry.CurrentUser.OpenSubKey(key.ShortcutVerbKeyPath));
    }

    [Fact]
    public void Register_сравнивает_путь_без_учёта_регистра()
    {
        using var key = new TestRegistryKey();
        var service = new ContextMenuService(key.VerbKeyPath);
        service.Register(@"C:\Apps\IconManager.exe");

        Assert.True(service.IsRegistered(@"c:\apps\iconmanager.exe"));
        Assert.True(service.IsRegistered(@"C:\Apps\IconManager.exe"));
    }

    [Fact]
    public void Sync_включает_и_выключает_пункт_меню()
    {
        using var key = new TestRegistryKey();
        var service = new ContextMenuService(key.VerbKeyPath);
        const string exe = @"C:\Apps\IconManager.exe";

        service.Sync(exe, enabled: true);
        Assert.True(service.IsRegistered(exe));

        service.Sync(exe, enabled: false);
        Assert.False(service.IsRegistered());
        Assert.Null(service.GetRegisteredCommand());

        // Повторное удаление не бросает исключение.
        service.Unregister();
        Assert.False(service.IsRegistered());
    }

    [Fact]
    public void Register_с_пустым_путём_бросает_исключение()
    {
        using var key = new TestRegistryKey();
        var service = new ContextMenuService(key.VerbKeyPath);

        Assert.Throws<ArgumentException>(() => service.Register("  "));
        Assert.False(service.IsRegistered());
    }

    [Fact]
    public void Удаление_тестового_ключа_реестра_не_оставляет_следов()
    {
        var key = new TestRegistryKey();
        var service = new ContextMenuService(key.VerbKeyPath);
        service.Register(@"C:\Apps\IconManager.exe");
        Assert.True(service.IsRegistered());

        key.Dispose();

        Assert.False(service.IsRegistered());
        using var parent = Registry.CurrentUser.OpenSubKey(@"Software\IconManagerTests");
        if (parent is not null)
        {
            Assert.DoesNotContain(key.RelativePath.Split('\\').Last(), parent.GetSubKeyNames());
        }
    }
}
