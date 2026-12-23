using IconManager.Windows;
using Xunit;

namespace IconManager.Tests;

public class FolderGuardTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("C:\\bad\0path")]
    public void Некорректные_пути_блокируются(string? path)
    {
        var result = FolderGuard.Check(path!);
        Assert.False(result.CanModify);
        Assert.False(string.IsNullOrWhiteSpace(result.BlockReason));
    }

    [Fact]
    public void Корни_дисков_и_системные_папки_блокируются()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;

        var drive = FolderGuard.Check(root);
        Assert.False(drive.CanModify);
        Assert.Contains("Корень диска", drive.BlockReason);

        var driveNoSlash = FolderGuard.Check(root.TrimEnd('\\'));
        Assert.False(driveNoSlash.CanModify);

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.False(FolderGuard.Check(windows).CanModify);
        Assert.False(FolderGuard.Check(Path.Combine(windows, "System32")).CanModify);
        Assert.False(FolderGuard.Check(Path.Combine(windows, "System32", "drivers")).CanModify);

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(programFiles))
        {
            var result = FolderGuard.Check(Path.Combine(programFiles, "SomeApp"));
            Assert.False(result.CanModify);
            Assert.Contains("защищены", result.BlockReason);
        }

        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrEmpty(programFilesX86))
        {
            Assert.False(FolderGuard.Check(Path.Combine(programFilesX86, "SomeApp")).CanModify);
        }

        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (!string.IsNullOrEmpty(programData))
        {
            Assert.False(FolderGuard.Check(Path.Combine(programData, "SomeApp")).CanModify);
        }
    }

    [Fact]
    public void Особые_папки_пользователя_блокируются_только_в_корне()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.False(FolderGuard.Check(profile).CanModify);

        // Вложенная папка в профиле (вне системных каталогов и OneDrive) разрешена.
        var nested = Path.Combine(profile, "IconManagerGuardTestFolder");
        var nestedResult = FolderGuard.Check(nested);
        Assert.True(nestedResult.CanModify, nestedResult.BlockReason);
        Assert.Null(nestedResult.Warning);
    }

    [Fact]
    public void Временные_папки_разрешены()
    {
        using var temp = new TempDirectory();
        var result = FolderGuard.Check(temp.Root);
        Assert.True(result.CanModify, result.BlockReason);
        Assert.Null(result.Warning);
        Assert.Null(result.BlockReason);
    }

    [Theory]
    [InlineData("shell:RecycleBinFolder")]
    [InlineData("::{645FF040-5081-101B-9F08-00AA002F954E}")]
    [InlineData(@"C:\$Recycle.Bin")]
    [InlineData(@"C:\$Recycle.Bin\S-1-5-21-1000")]
    [InlineData(@"D:\RECYCLER\S-1-5-21")]
    public void Корзина_блокируется(string path)
    {
        var result = FolderGuard.Check(path);
        Assert.False(result.CanModify);
        Assert.Contains("Корзина", result.BlockReason);
    }

    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\server\share\")]
    [InlineData(@"\\server\share/")]
    public void Корень_сетевой_шары_блокируется(string path)
    {
        var result = FolderGuard.Check(path);
        Assert.False(result.CanModify);
        Assert.Contains("сетевой", result.BlockReason);
    }

    [Theory]
    [InlineData(@"\\server\share\folder")]
    [InlineData(@"\\server\share\folder\sub")]
    public void Папки_на_сетевом_диске_разрешены_с_предупреждением(string path)
    {
        var result = FolderGuard.Check(path);
        Assert.True(result.CanModify, result.BlockReason);
        Assert.NotNull(result.Warning);
        Assert.Contains("Сетевая папка", result.Warning);
        Assert.Null(result.BlockReason);
    }

    [Fact]
    public void Папка_в_OneDrive_разрешена_с_предупреждением()
    {
        using var temp = new TempDirectory();
        var fakeRoot = temp.Combine("FakeOneDrive");
        var nested = Path.Combine(fakeRoot, "Проекты", "Отчёты");

        // Проверка FolderGuard не обращается к диску, поэтому путь может не существовать.
        var previous = Environment.GetEnvironmentVariable("OneDriveConsumer");
        try
        {
            Environment.SetEnvironmentVariable("OneDriveConsumer", fakeRoot);
            var result = FolderGuard.Check(nested);
            Assert.True(result.CanModify, result.BlockReason);
            Assert.NotNull(result.Warning);
            Assert.Contains("OneDrive", result.Warning);

            // Сам корень OneDrive — особая папка, менять его иконку нельзя.
            var rootResult = FolderGuard.Check(fakeRoot);
            Assert.False(rootResult.CanModify);
            Assert.NotNull(rootResult.BlockReason);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OneDriveConsumer", previous);
        }

        // После сброса переменной предупреждение о OneDrive не выдаётся.
        var after = FolderGuard.Check(nested);
        Assert.True(after.CanModify);
        Assert.Null(after.Warning);
    }

    [Theory]
    [InlineData(@"C:\Data", @"C:\Data", true)]
    [InlineData(@"c:\data", @"C:\Data", true)]
    [InlineData(@"C:\Data\Sub", @"C:\Data", true)]
    [InlineData(@"C:\Data2", @"C:\Data", false)]
    [InlineData(@"C:\Data", @"C:\Data\Sub", false)]
    [InlineData(@"D:\Data", @"C:\Data", false)]
    public void IsSameOrUnder_сравнивает_пути(string path, string directory, bool expected) =>
        Assert.Equal(expected, FolderGuard.IsSameOrUnder(path, directory));

    [Fact]
    public void NormalizeFolderPath_убирает_лишние_разделители_и_пробелы()
    {
        using var temp = new TempDirectory();
        Assert.Equal(temp.Root, FolderGuard.NormalizeFolderPath("  " + temp.Root + "\\  "));
        Assert.Equal(temp.Root, FolderGuard.NormalizeFolderPath(temp.Root + "/"));

        var root = Path.GetPathRoot(temp.Root)!;
        Assert.Equal(root, FolderGuard.NormalizeFolderPath(root));
    }
}
