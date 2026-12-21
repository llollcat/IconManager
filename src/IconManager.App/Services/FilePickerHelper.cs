using Windows.Storage.Pickers;
using WinRT.Interop;

namespace IconManager.App.Services;

/// <summary>Системный диалог выбора файла, привязанный к окну приложения.</summary>
public static class FilePickerHelper
{
    /// <summary>Открывает выбор одного файла с указанными расширениями (например, ".ico", ".png"). Возвращает null при отмене.</summary>
    public static async Task<string?> PickFileAsync(string title, params string[] extensions)
    {
        var picker = CreatePicker(extensions);
        if (picker is null)
        {
            return null;
        }

        var file = await picker.PickSingleFileAsync();
        return string.IsNullOrWhiteSpace(file?.Path) ? null : file.Path;
    }

    /// <summary>Открывает выбор нескольких файлов с указанными расширениями (например, ".lnk").</summary>
    public static async Task<IReadOnlyList<string>> PickFilesAsync(string title, params string[] extensions)
    {
        var picker = CreatePicker(extensions);
        if (picker is null)
        {
            return Array.Empty<string>();
        }

        var files = await picker.PickMultipleFilesAsync();
        if (files is null || files.Count == 0)
        {
            return Array.Empty<string>();
        }

        var result = new List<string>(files.Count);
        foreach (var file in files)
        {
            if (!string.IsNullOrWhiteSpace(file.Path))
            {
                result.Add(file.Path);
            }
        }

        return result;
    }

    private static FileOpenPicker? CreatePicker(string[] extensions)
    {
        var window = App.MainWindow;
        if (window is null)
        {
            return null;
        }

        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.ComputerFolder,
            ViewMode = PickerViewMode.Thumbnail,
        };

        foreach (var extension in extensions)
        {
            var normalized = extension.StartsWith('.') ? extension : "." + extension;
            picker.FileTypeFilter.Add(normalized.ToLowerInvariant());
        }

        if (picker.FileTypeFilter.Count == 0)
        {
            picker.FileTypeFilter.Add("*");
        }

        var hwnd = WindowNative.GetWindowHandle(window);
        InitializeWithWindow.Initialize(picker, hwnd);
        return picker;
    }
}
