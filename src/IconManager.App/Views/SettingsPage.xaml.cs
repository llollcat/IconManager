using System.Diagnostics;
using IconManager.App.Services;
using IconManager.App.ViewModels;
using IconManager.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IconManager.App.Views;

/// <summary>Страница «Настройки».</summary>
public sealed partial class SettingsPage : Page
{
    private readonly AppServices _services;

    public SettingsViewModel ViewModel { get; }

    public SettingsPage(AppServices services)
    {
        _services = services;
        ViewModel = new SettingsViewModel(services);
        InitializeComponent();
    }

    /// <summary>Вызывается при переходе на страницу — перечитывает настройки.</summary>
    public void OnNavigatedTo()
    {
        ViewModel.Refresh();
    }

    private async void OnChangeLibraryClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await FolderPickerHelper.PickFoldersAsync(multiple: false);
            if (folders.Count == 0)
            {
                return;
            }

            var oldPath = _services.Library.LibraryPath;
            string newPath;
            try
            {
                newPath = Path.GetFullPath(folders[0]).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch (Exception ex)
            {
                ViewModel.ShowError("Некорректный путь", ex.Message);
                return;
            }

            if (string.Equals(newPath, oldPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                ViewModel.ShowInfo(InfoBarSeverity.Informational, "Библиотека уже в этой папке", oldPath);
                return;
            }

            var guard = FolderGuard.Check(newPath);
            if (!guard.CanModify)
            {
                ViewModel.ShowInfo(InfoBarSeverity.Warning, "Эту папку нельзя использовать для библиотеки", guard.BlockReason ?? "Выберите другую папку.");
                return;
            }

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Перенести библиотеку иконок?",
                PrimaryButtonText = "Перенести",
                CloseButtonText = "Отмена",
                DefaultButton = ContentDialogButton.Close,
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = $"Файлы библиотеки будут перенесены из папки:\n{oldPath}\n\nв папку:\n{newPath}\n\n" +
                           "Уже применённые к папкам иконки будут ссылаться на старый путь. После переноса запустите «Исправить иконки в папке…», чтобы обновить пути в desktop.ini.",
                },
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            await ViewModel.MoveLibraryAsync(newPath);
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Ошибка смены папки библиотеки", ex);
            ViewModel.ShowError("Не удалось изменить папку библиотеки", ex.Message);
        }
    }

    private async void OnRepairClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await FolderPickerHelper.PickFoldersAsync(multiple: false);
            if (folders.Count == 0)
            {
                return;
            }

            await ViewModel.RepairAsync(folders[0]);
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Ошибка запуска починки иконок", ex);
            ViewModel.ShowError("Не удалось запустить починку", ex.Message);
        }
    }

    private void OnDefaultColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is ColorChipOption chip)
        {
            ViewModel.SelectDefaultColor(chip.Hex);
        }
    }

    private async void OnSyncClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.SyncIndexAsync();
    }

    private async void OnRestartExplorerClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Перезапустить Проводник?",
                PrimaryButtonText = "Перезапустить",
                CloseButtonText = "Отмена",
                DefaultButton = ContentDialogButton.Close,
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = "Все окна Проводника закроются и откроются заново. Несохранённые данные в открытых программах это не затронет. Обычно перезапуск нужен, чтобы Проводник сразу показал новые пункты меню и обновлённые значки папок.",
                },
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            await Task.Run(ExplorerService.RestartExplorer);
            ViewModel.ShowInfo(InfoBarSeverity.Success, "Проводник перезапущен", "Значки и пункты контекстного меню должны обновиться.");
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось перезапустить Проводник", ex);
            ViewModel.ShowError("Не удалось перезапустить Проводник", ex.Message);
        }
    }

    private void OnOpenLogClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _services.Logger.Info("Журнал открыт пользователем из настроек.");
            OpenWithShell(_services.Logger.LogFilePath, createDirectory: false);
        }
        catch (Exception ex)
        {
            ViewModel.ShowError("Не удалось открыть журнал", ex.Message);
        }
    }

    private void OnOpenDataFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            OpenWithShell(_services.Paths.RootDirectory, createDirectory: true);
        }
        catch (Exception ex)
        {
            ViewModel.ShowError("Не удалось открыть папку", ex.Message);
        }
    }

    private void OnOpenLibraryFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _services.Library.EnsureCreated();
            OpenWithShell(_services.Library.LibraryPath, createDirectory: true);
        }
        catch (Exception ex)
        {
            ViewModel.ShowError("Не удалось открыть папку библиотеки", ex.Message);
        }
    }

    private async void OnLicensesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                IsTextSelectionEnabled = true,
                Text =
                    "Icon Manager 1.0.0\n\n" +
                    "Программа распространяется как есть, без каких-либо гарантий.\n\n" +
                    "Simple Icons (каталог брендов и SVG-иконки)\n" +
                    "Лицензия CC0 1.0 Universal. Названия и логотипы брендов являются товарными знаками их владельцев; иконки предоставлены для удобства идентификации и не означают одобрения со стороны правообладателей. Источник: simpleicons.org.\n\n" +
                    "Lucide (встроенный набор общих иконок)\n" +
                    "Лицензия ISC. Исходные SVG-файлы распространяются по лицензии ISC; программный код Icon Manager распространяется отдельно.\n\n" +
                    "Библиотеки: .NET и Windows App SDK (MIT), CommunityToolkit.Mvvm и WinUI Controls (MIT), SkiaSharp (BSD-3-Clause), Svg.Skia (MIT), xUnit.net (Apache-2.0).",
            };

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Лицензии и сторонние компоненты",
                CloseButtonText = "Закрыть",
                DefaultButton = ContentDialogButton.Close,
                Content = new ScrollViewer
                {
                    MaxHeight = 420,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = text,
                },
            };

            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось показать диалог лицензий: {ex.Message}");
        }
    }

    private static void OpenWithShell(string path, bool createDirectory)
    {
        if (createDirectory)
        {
            var dir = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir ?? path}\"") { UseShellExecute = true });
            return;
        }

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Файл ещё не создан.", path);
        }

        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
