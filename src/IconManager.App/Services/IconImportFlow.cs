using IconManager.App.Models;
using IconManager.App.Views;
using IconManager.Core.Models;
using IconManager.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IconManager.App.Services;

/// <summary>Общие сценарии добавления своих иконок: из файла изображения и из ресурсов EXE/DLL (включая ярлыки на них).</summary>
public static class IconImportFlow
{
    public static async Task<LibraryEntry?> PickImageFileAsync(AppServices services, XamlRoot xamlRoot)
    {
        var path = await FilePickerHelper.PickFileAsync(
            "Выберите файл иконки",
            ".ico", ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".svg");
        if (path is null)
        {
            return null;
        }

        return await services.Catalog.ImportImageFileAsync(path);
    }

    public static async Task<LibraryEntry?> PickExecutableIconAsync(AppServices services, XamlRoot xamlRoot)
    {
        var path = await FilePickerHelper.PickFileAsync(
            "Выберите EXE, DLL или ярлык",
            ".exe", ".dll", ".lnk");
        if (path is null)
        {
            return null;
        }

        var sourcePath = path;
        string? sourceLabel = null;

        if (!TryResolveExecutableSource(path, out sourcePath, out sourceLabel, out var errorTitle, out var errorMessage))
        {
            await ShowMessageAsync(xamlRoot, errorTitle!, errorMessage!);
            return null;
        }

        IReadOnlyList<ExtractedExecutableIcon> extracted;
        try
        {
            extracted = await Task.Run(() => ExecutableIconExtractor.ExtractAll(sourcePath));
        }
        catch (Exception ex)
        {
            services.Logger.Warn($"Не удалось извлечь иконки из «{sourcePath}»: {ex.Message}");
            extracted = Array.Empty<ExtractedExecutableIcon>();
        }

        if (extracted.Count == 0)
        {
            await ShowMessageAsync(
                xamlRoot,
                "В файле нет иконок",
                $"В «{Path.GetFileName(sourcePath)}» не найдено ресурсов-иконок, которые можно извлечь.");
            return null;
        }

        var choices = new List<ExecutableIconChoice>(extracted.Count);
        foreach (var item in extracted)
        {
            var preview = await BitmapHelper.FromBytesAsync(item.Png);
            choices.Add(new ExecutableIconChoice(item.Index, item.Png, preview, $"Иконка {item.Index + 1}"));
        }

        var dialog = new ExecutableIconPickerDialog(
            sourcePath,
            choices,
            Path.GetFileNameWithoutExtension(path),
            sourceLabel)
        {
            XamlRoot = xamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary || dialog.SelectedChoice is null)
        {
            return null;
        }

        return await services.Catalog.ImportExecutableIconAsync(
            sourcePath,
            dialog.SelectedChoice.Index,
            dialog.SelectedChoice.Png,
            dialog.IconTitle);
    }

    /// <summary>
    /// Если выбран ярлык (.lnk), находит EXE/DLL, из которого нужно извлекать иконки:
    /// цель ярлыка, а если цель не программа — файл собственной иконки ярлыка.
    /// </summary>
    public static bool TryResolveExecutableSource(
        string path,
        out string sourcePath,
        out string? sourceLabel,
        out string? errorTitle,
        out string? errorMessage)
    {
        sourcePath = path;
        sourceLabel = null;
        errorTitle = null;
        errorMessage = null;

        if (!ShortcutService.IsShortcutPath(path))
        {
            return true;
        }

        var info = ShortcutService.Resolve(path);
        if (info is null)
        {
            errorTitle = "Не удалось прочитать ярлык";
            errorMessage = $"Файл «{Path.GetFileName(path)}» не является корректным ярлыком Windows.";
            return false;
        }

        if (IsExecutableOrLibrary(info.TargetPath) && File.Exists(info.TargetPath))
        {
            sourcePath = info.TargetPath;
        }
        else if (info.HasCustomIcon && IsExecutableOrLibrary(info.IconPath) && File.Exists(info.IconPath))
        {
            // Ярлык ведёт не на программу, но его собственная иконка взята из EXE/DLL.
            sourcePath = info.IconPath;
        }
        else
        {
            var targetText = string.IsNullOrWhiteSpace(info.TargetPath) ? "неизвестно" : info.TargetPath;
            errorTitle = "Ярлык не указывает на EXE или DLL";
            errorMessage = $"«{Path.GetFileName(path)}» ведёт к «{targetText}». Выберите ярлык программы или файл EXE/DLL.";
            return false;
        }

        sourceLabel = $"{Path.GetFileName(path)} → {Path.GetFileName(sourcePath)}";
        return true;
    }

    private static bool IsExecutableOrLibrary(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(extension, ".dll", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task ShowMessageAsync(XamlRoot xamlRoot, string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Title = title,
            CloseButtonText = "Закрыть",
            DefaultButton = ContentDialogButton.Close,
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
            },
        };

        await dialog.ShowAsync();
    }
}
