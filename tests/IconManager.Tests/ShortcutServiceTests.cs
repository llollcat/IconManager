using System.Runtime.InteropServices;
using IconManager.Windows;
using Xunit;

namespace IconManager.Tests;

public class ShortcutServiceTests
{
    private static void CreateShortcut(string lnkPath, string targetPath, string? iconLocation = null, string? arguments = null)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell");
        Assert.NotNull(type);
        dynamic shell = Activator.CreateInstance(type!)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            try
            {
                shortcut.TargetPath = targetPath;
                if (arguments is not null)
                {
                    shortcut.Arguments = arguments;
                }

                if (iconLocation is not null)
                {
                    shortcut.IconLocation = iconLocation;
                }

                shortcut.Save();
            }
            finally
            {
                Marshal.FinalReleaseComObject(shortcut);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }

    [Fact]
    public void Resolve_читает_цель_и_аргументы_ярлыка()
    {
        using var temp = new TempDirectory();
        var target = temp.CreateFile("program.exe", "MZ");
        var lnk = temp.Combine("Program.lnk");
        CreateShortcut(lnk, target, arguments: "--open");

        var info = ShortcutService.Resolve(lnk);

        Assert.NotNull(info);
        Assert.Equal(Path.GetFullPath(lnk), info!.ShortcutPath, ignoreCase: true);
        Assert.Equal(Path.GetFullPath(target), info.TargetPath, ignoreCase: true);
        Assert.Equal("--open", info.Arguments);
        Assert.False(info.HasCustomIcon);
        Assert.Equal(Path.GetFullPath(target), ShortcutService.TryResolveTarget(lnk), ignoreCase: true);
    }

    [Fact]
    public void Resolve_разворачивает_цепочку_ярлыков()
    {
        using var temp = new TempDirectory();
        var target = temp.CreateFile("app.exe", "MZ");
        var first = temp.Combine("First.lnk");
        var second = temp.Combine("Second.lnk");
        CreateShortcut(first, target);
        CreateShortcut(second, first);

        var info = ShortcutService.Resolve(second);

        Assert.NotNull(info);
        Assert.Equal(Path.GetFullPath(target), info!.TargetPath, ignoreCase: true);
    }

    [Fact]
    public void SetIcon_и_RemoveIcon_меняют_собственную_иконку_ярлыка()
    {
        using var temp = new TempDirectory();
        var target = temp.CreateFile("program.exe", "MZ");
        var ico = temp.CreateFile("custom.ico", "icon");
        var lnk = temp.Combine("Program.lnk");
        CreateShortcut(lnk, target);

        Assert.False(ShortcutService.TryGetCurrentIcon(lnk, out _, out _));

        ShortcutService.SetIcon(lnk, ico, 0);

        Assert.True(ShortcutService.TryGetCurrentIcon(lnk, out var iconPath, out var iconIndex));
        Assert.Equal(Path.GetFullPath(ico), iconPath, ignoreCase: true);
        Assert.Equal(0, iconIndex);
        var info = ShortcutService.Resolve(lnk);
        Assert.NotNull(info);
        Assert.True(info!.HasCustomIcon);
        Assert.Equal(Path.GetFullPath(target), info.TargetPath, ignoreCase: true);

        var removed = ShortcutService.RemoveIcon(lnk);
        Assert.True(removed.HadCustomIcon);
        Assert.False(ShortcutService.TryGetCurrentIcon(lnk, out _, out _));
        var after = ShortcutService.Resolve(lnk);
        Assert.NotNull(after);
        Assert.False(after!.HasCustomIcon);
        Assert.Equal(Path.GetFullPath(target), after.TargetPath, ignoreCase: true);

        Assert.False(ShortcutService.RemoveIcon(lnk).HadCustomIcon);
    }

    [Fact]
    public void Resolve_некорректного_файла_возвращает_null()
    {
        using var temp = new TempDirectory();
        var lnk = temp.CreateFile("broken.lnk", "not a shortcut");

        Assert.Null(ShortcutService.Resolve(lnk));
        Assert.Null(ShortcutService.Resolve(temp.Combine("missing.lnk")));
        Assert.Null(ShortcutService.Resolve(temp.Combine("plain.txt")));
        Assert.True(ShortcutService.IsShortcutPath("C:\\Temp\\File.LNK"));
        Assert.False(ShortcutService.IsShortcutPath("C:\\Temp\\File.exe"));
    }

    [Fact]
    public void SetIcon_портативный_копирует_иконку_рядом_с_ярлыком_и_удаляет_её()
    {
        using var temp = new TempDirectory();
        var target = temp.CreateFile("program.exe", "MZ");
        var ico = temp.CreateFile("custom.ico", "icon-bytes");
        var lnk = temp.Combine("Program.lnk");
        CreateShortcut(lnk, target);

        ShortcutService.SetIcon(lnk, ico, 0, portable: true);

        var portable = PortableIcons.GetShortcutIconPath(lnk);
        Assert.True(File.Exists(portable));
        Assert.Equal(File.ReadAllBytes(ico), File.ReadAllBytes(portable));
        Assert.True((File.GetAttributes(portable) & FileAttributes.Hidden) != 0);
        Assert.True(ShortcutService.TryGetCurrentIcon(lnk, out var iconPath, out var iconIndex));
        Assert.Equal(portable, iconPath, ignoreCase: true);
        Assert.Equal(0, iconIndex);

        var removed = ShortcutService.RemoveIcon(lnk);
        Assert.True(removed.HadCustomIcon);
        Assert.False(File.Exists(portable));
        Assert.False(ShortcutService.TryGetCurrentIcon(lnk, out _, out _));
        var info = ShortcutService.Resolve(lnk);
        Assert.NotNull(info);
        Assert.Equal(Path.GetFullPath(target), info!.TargetPath, ignoreCase: true);
    }

    [Fact]
    public void SetIcon_обычный_удаляет_старый_портативный_файл()
    {
        using var temp = new TempDirectory();
        var target = temp.CreateFile("program.exe", "MZ");
        var ico = temp.CreateFile("custom.ico", "icon-bytes");
        var lnk = temp.Combine("Program.lnk");
        CreateShortcut(lnk, target);
        ShortcutService.SetIcon(lnk, ico, 0, portable: true);
        var portable = PortableIcons.GetShortcutIconPath(lnk);
        Assert.True(File.Exists(portable));

        ShortcutService.SetIcon(lnk, ico, 0, portable: false);

        Assert.False(File.Exists(portable));
        Assert.True(ShortcutService.TryGetCurrentIcon(lnk, out var iconPath, out _));
        Assert.Equal(Path.GetFullPath(ico), iconPath, ignoreCase: true);
    }

    [Fact]
    public void PortableIcons_не_считает_съёмным_обычный_и_сетевой_путь()
    {
        Assert.False(PortableIcons.IsRemovablePath(null));
        Assert.False(PortableIcons.IsRemovablePath(""));
        Assert.False(PortableIcons.IsRemovablePath(@"C:\Temp\file.txt"));
        Assert.False(PortableIcons.IsRemovablePath(@"\\server\share\file.txt"));
        Assert.EndsWith(
            @"\Program.iconmanager.ico",
            PortableIcons.GetShortcutIconPath(@"C:\Apps\Program.lnk"),
            StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(
            PortableIcons.FolderIconFileName,
            PortableIcons.GetFolderIconPath(@"C:\Apps\Folder"),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CheckShortcut_пропускает_обычный_ярлык_и_блокирует_не_ярлык()
    {
        using var temp = new TempDirectory();
        var target = temp.CreateFile("program.exe", "MZ");
        var lnk = temp.Combine("Program.lnk");
        CreateShortcut(lnk, target);
        var text = temp.CreateFile("note.txt", "x");

        Assert.True(FolderGuard.CheckShortcut(lnk).CanModify);
        Assert.False(FolderGuard.CheckShortcut(text).CanModify);
        Assert.False(FolderGuard.CheckShortcut(temp.Combine("missing.lnk")).CanModify);
    }
}
