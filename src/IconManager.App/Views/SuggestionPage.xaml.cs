using IconManager.App.Services;
using IconManager.App.ViewModels;
using IconManager.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace IconManager.App.Views;

/// <summary>Страница «Подбор»: массовый подбор иконок для папок.</summary>
public sealed partial class SuggestionPage : Page
{
    private readonly AppServices _services;

    public SuggestionViewModel ViewModel { get; }

    public SuggestionPage(AppServices services)
    {
        _services = services;
        ViewModel = services.Suggestions;
        InitializeComponent();
        SuggestionsList.ItemsSource = ViewModel.GroupedRows.View;
    }

    public Task AddFoldersAsync(IEnumerable<string> folders) => ViewModel.AddFoldersAsync(folders);

    private async void OnAddFoldersClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await FolderPickerHelper.PickFoldersAsync(multiple: true);
            if (folders.Count > 0)
            {
                await ViewModel.AddFoldersAsync(folders);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось выбрать папки", ex);
            ViewModel.ShowError("Не удалось открыть выбор папок", ex.Message);
        }
    }

    private async void OnAddShortcutsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var shortcuts = await FilePickerHelper.PickFilesAsync("Выберите ярлыки (.lnk)", ".lnk");
            if (shortcuts.Count > 0)
            {
                await ViewModel.AddFoldersAsync(shortcuts);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось выбрать ярлыки", ex);
            ViewModel.ShowError("Не удалось открыть выбор ярлыков", ex.Message);
        }
    }

    private void OnConfirmAllClick(object sender, RoutedEventArgs e)
    {
        ViewModel.ConfirmAllSuggested();
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        ViewModel.ClearAll();
    }

    private async void OnApplyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.ApplyConfirmedAsync();
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Ошибка при применении иконок", ex);
            ViewModel.ShowError("Не удалось применить иконки", ex.Message);
        }
    }

    private async void OnChangeIconClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not FolderSuggestionRow row)
        {
            return;
        }

        try
        {
            var dialog = new IconPickerDialog(_services, row.SuggestedIcon, row.Style, row.ColorHex, row.FolderName)
            {
                XamlRoot = XamlRoot,
            };

            var result = await dialog.ShowAsync();
            if (result != ContentDialogResult.Primary || dialog.Result is null)
            {
                return;
            }

            var choice = dialog.Result;
            ViewModel.ShowInfo(InfoBarSeverity.Informational, "Подготовка иконки…", "Иконка сохраняется в библиотеку.");

            var prepared = await _services.Catalog.PrepareLibraryIconAsync(choice.Icon, choice.Style, choice.NormalizedColorHex);
            var preview = await _services.Catalog.GetPreviewImageAsync(choice.Icon, choice.Style, choice.NormalizedColorHex, 96);
            _services.Catalog.ReloadLibrary();

            row.SetCustomChoice(choice.Icon, choice.Style, choice.NormalizedColorHex, prepared, preview);
            ViewModel.UpdateState();
            ViewModel.CloseInfo();
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось подготовить выбранную иконку", ex);
            ViewModel.ShowError("Не удалось подготовить иконку", ex.Message);
        }
    }

    private async void OnMoreActionsClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not FolderSuggestionRow row)
        {
            return;
        }

        var flyout = new MenuFlyout();
        var removeIcon = new MenuFlyoutItem
        {
            Text = "Вернуть стандартную иконку",
            Icon = new FontIcon { Glyph = "\uE72C", FontSize = 12 },
        };
        removeIcon.Click += async (_, _) =>
        {
            try
            {
                await ViewModel.RemoveIconAsync(row);
            }
            catch (Exception ex)
            {
                _services.Logger.Error("Не удалось вернуть стандартную иконку", ex);
                ViewModel.ShowError("Не удалось вернуть стандартную иконку", ex.Message);
            }
        };

        var removeRow = new MenuFlyoutItem
        {
            Text = "Убрать из списка",
            Icon = new FontIcon { Glyph = "\uE74D", FontSize = 12 },
        };
        removeRow.Click += (_, _) => ViewModel.RemoveRow(row);

        flyout.Items.Add(removeIcon);
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(removeRow);

        try
        {
            flyout.ShowAt(button, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось открыть меню действий: {ex.Message}");
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            if (e.DragUIOverride is not null)
            {
                e.DragUIOverride.Caption = "Добавить папки и ярлыки для подбора иконок";
                e.DragUIOverride.IsCaptionVisible = true;
                e.DragUIOverride.IsGlyphVisible = true;
            }
        }
        else
        {
            e.AcceptedOperation = DataPackageOperation.None;
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var folders = new List<string>();
            foreach (var item in items)
            {
                if (item is StorageFolder folder && !string.IsNullOrWhiteSpace(folder.Path))
                {
                    folders.Add(folder.Path);
                }
                else if (item is StorageFile file &&
                         !string.IsNullOrWhiteSpace(file.Path) &&
                         ShortcutService.IsShortcutPath(file.Path))
                {
                    folders.Add(file.Path);
                }
            }

            if (folders.Count > 0)
            {
                await ViewModel.AddFoldersAsync(folders);
            }
            else
            {
                ViewModel.ShowInfo(InfoBarSeverity.Informational, "Нужны папки или ярлыки", "Перетащите в окно папки или ярлыки (.lnk) — остальные файлы пропускаются.");
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось обработать перетащенные папки и ярлыки", ex);
            ViewModel.ShowError("Не удалось добавить папки и ярлыки", ex.Message);
        }
    }
}
