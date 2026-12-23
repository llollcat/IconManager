using System.Diagnostics;
using IconManager.App.Models;
using IconManager.App.Services;
using IconManager.App.ViewModels;
using IconManager.Core.Models;
using IconManager.Core.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace IconManager.App.Views;

/// <summary>
/// Страница «Библиотека иконок»: единый каталог всех иконок с поиском, избранным вверху,
/// добавлением своих иконок и иконок из EXE/DLL/ярлыков, настройкой и применением к папкам.
/// </summary>
public sealed partial class LibraryPage : Page
{
    private readonly AppServices _services;
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _detailsCts;
    private IconTile? _selectedTile;
    private CatalogIcon? _selectedIcon;
    private string? _selectedFavoriteKey;

    public LibraryViewModel ViewModel { get; }

    public LibraryPage(AppServices services)
    {
        _services = services;
        ViewModel = services.LibraryVm;
        InitializeComponent();
        ViewModel.ViewRefreshed += OnViewRefreshed;
        var settings = _services.Settings.Current;
        Customizer.Configure(
            DefaultAppearance.ResolveStyle(settings),
            DefaultAppearance.ResolveColor(settings, null),
            null);
    }

    /// <summary>Вызывается при переходе на страницу: пересканирует папку библиотеки (включая пользовательские подпапки).</summary>
    public void OnNavigatedTo()
    {
        try
        {
            ViewModel.RefreshLibrary();
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось обновить библиотеку иконок: {ex.Message}");
        }
    }

    private void OnViewRefreshed()
    {
        var key = _selectedFavoriteKey;
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        var match = ViewModel.Tiles.FirstOrDefault(t =>
            string.Equals(t.Icon.FavoriteKey, key, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            ClearDetails();
            return;
        }

        if (!ReferenceEquals(CatalogGrid.SelectedItem, match))
        {
            CatalogGrid.SelectedItem = match;
        }
        else if (_selectedTile is not null)
        {
            UpdateFavoriteUi(match);
        }
    }

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            _ = DebounceSearchAsync(sender.Text, immediate: false);
        }
    }

    private void OnSearchQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        _ = DebounceSearchAsync(args.QueryText, immediate: true);
    }

    private async Task DebounceSearchAsync(string? query, bool immediate)
    {
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        try
        {
            if (!immediate)
            {
                await Task.Delay(220, cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cts.IsCancellationRequested)
        {
            return;
        }

        try
        {
            ViewModel.Search(query);
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Ошибка поиска по каталогу", ex);
            ViewModel.ShowError("Не удалось выполнить поиск", ex.Message);
        }
    }

    // ==================== Кнопка «+»: добавление иконок и действия библиотеки ====================

    private void OnAddButtonClick(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout();

        var addFile = new MenuFlyoutItem
        {
            Text = "Из файла… (ICO, PNG, SVG, JPG, BMP, WEBP)",
            Icon = new FontIcon { Glyph = "\uE8E5", FontSize = 12 },
        };
        addFile.Click += async (_, _) => await AddImageFileAsync();

        var addExe = new MenuFlyoutItem
        {
            Text = "Из EXE, DLL или ярлыка…",
            Icon = new FontIcon { Glyph = "\uE71D", FontSize = 12 },
        };
        addExe.Click += async (_, _) => await AddExecutableIconAsync();

        var rescan = new MenuFlyoutItem
        {
            Text = "Пересканировать папку библиотеки",
            Icon = new FontIcon { Glyph = "\uE72C", FontSize = 12 },
        };
        rescan.Click += (_, _) => RescanLibrary();

        var openFolder = new MenuFlyoutItem
        {
            Text = "Открыть папку библиотеки",
            Icon = new FontIcon { Glyph = "\uE8B7", FontSize = 12 },
        };
        openFolder.Click += (_, _) => OpenLibraryFolder();

        var sync = new MenuFlyoutItem
        {
            Text = "Обновить каталог Simple Icons",
            Icon = new FontIcon { Glyph = "\uE895", FontSize = 12 },
        };
        sync.Click += async (_, _) => await SyncCatalogAsync();

        flyout.Items.Add(addFile);
        flyout.Items.Add(addExe);
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(rescan);
        flyout.Items.Add(openFolder);
        flyout.Items.Add(sync);

        try
        {
            flyout.ShowAt(AddButton, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось открыть меню добавления иконок: {ex.Message}");
        }
    }

    private async Task AddImageFileAsync()
    {
        try
        {
            var entry = await IconImportFlow.PickImageFileAsync(_services, XamlRoot);
            if (entry is not null)
            {
                await SelectImportedAsync(entry);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось импортировать иконку из файла", ex);
            ViewModel.ShowError("Не удалось добавить иконку из файла", ex.Message);
        }
    }

    private async Task AddExecutableIconAsync()
    {
        try
        {
            var entry = await IconImportFlow.PickExecutableIconAsync(_services, XamlRoot);
            if (entry is not null)
            {
                await SelectImportedAsync(entry);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось импортировать иконку из EXE/DLL/ярлыка", ex);
            ViewModel.ShowError("Не удалось добавить иконку из EXE, DLL или ярлыка", ex.Message);
        }
    }

    /// <summary>Показывает добавленную иконку в сетке и выбирает её.</summary>
    private async Task SelectImportedAsync(LibraryEntry entry)
    {
        var key = LibraryIcon.MakeFavoriteKey(entry.IcoFile);
        var title = string.IsNullOrWhiteSpace(entry.Title) ? entry.Slug : entry.Title;

        // Ищем по названию, чтобы новая иконка точно попала в текущий список.
        SearchBox.Text = title;
        ViewModel.Search(title);
        await Task.Yield();

        var tile = ViewModel.Tiles.FirstOrDefault(t =>
            string.Equals(t.Icon.FavoriteKey, key, StringComparison.OrdinalIgnoreCase));
        if (tile is not null)
        {
            CatalogGrid.SelectedItem = tile;
            CatalogGrid.ScrollIntoView(tile);
        }
        else
        {
            SearchBox.Text = string.Empty;
            ViewModel.Search(null);
            await Task.Yield();
            var fallback = ViewModel.Tiles.FirstOrDefault(t =>
                string.Equals(t.Icon.FavoriteKey, key, StringComparison.OrdinalIgnoreCase));
            if (fallback is not null)
            {
                CatalogGrid.SelectedItem = fallback;
                CatalogGrid.ScrollIntoView(fallback);
            }
        }
    }

    private void RescanLibrary()
    {
        try
        {
            ViewModel.RefreshLibrary();
            ViewModel.ShowInfo(
                InfoBarSeverity.Informational,
                "Библиотека пересканирована",
                $"Иконок в библиотеке: {_services.Catalog.LibraryCount} · всего в каталоге: {_services.Catalog.TotalCount}.");
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось пересканировать библиотеку", ex);
            ViewModel.ShowError("Не удалось пересканировать библиотеку", ex.Message);
        }
    }

    private void OpenLibraryFolder()
    {
        try
        {
            _services.Library.EnsureCreated();
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_services.Library.LibraryPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось открыть папку библиотеки: {ex.Message}");
            ViewModel.ShowError("Не удалось открыть папку библиотеки", ex.Message);
        }
    }

    private async Task SyncCatalogAsync()
    {
        SyncRetryButton.IsEnabled = false;
        ViewModel.ShowInfo(InfoBarSeverity.Informational, "Обновление каталога иконок…", "Загружаем индекс Simple Icons из доступных источников.");
        try
        {
            await ViewModel.SyncAsync();
        }
        finally
        {
            SyncRetryButton.IsEnabled = true;
        }
    }

    private async void OnRetrySyncClick(object sender, RoutedEventArgs e)
    {
        await SyncCatalogAsync();
    }

    // ==================== Сетка и панель выбранной иконки ====================

    private void OnCatalogSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CatalogGrid.SelectedItem is IconTile tile)
        {
            SelectTile(tile);
        }
    }

    private void SelectTile(IconTile tile)
    {
        _selectedTile = tile;
        _selectedIcon = tile.Icon;
        _selectedFavoriteKey = tile.Icon.FavoriteKey;

        DetailsPlaceholder.Visibility = Visibility.Collapsed;
        DetailsPanel.Visibility = Visibility.Visible;
        DetailsTitle.Text = tile.Icon.Title;

        if (string.Equals(tile.Icon.Source, IconSources.SimpleIcons, StringComparison.OrdinalIgnoreCase))
        {
            DetailsLink.NavigateUri = new Uri(tile.Icon.SimpleIconsUrl);
            DetailsLink.Visibility = Visibility.Visible;
        }
        else
        {
            DetailsLink.Visibility = Visibility.Collapsed;
        }

        var native = CatalogService.IsNativeIcon(tile.Icon);
        Customizer.Visibility = native ? Visibility.Collapsed : Visibility.Visible;
        SaveButton.Visibility = native ? Visibility.Collapsed : Visibility.Visible;
        DetailsHintText.Text = native
            ? "Готовая иконка из библиотеки: примените её к папке. Файл можно заменить или удалить (кроме папки default)."
            : "При применении иконка сохраняется в библиотеку (icons\\*.ico и library.json) и прописывается в desktop.ini выбранной папки.";

        if (!native)
        {
            // Цвет берём из плитки (он уже учитывает режим цвета по умолчанию), стиль — из настроек по умолчанию.
            Customizer.Configure(DefaultAppearance.ResolveStyle(_services.Settings.Current), tile.PreviewColorHex, tile.Icon.Hex);
        }

        UpdateFavoriteUi(tile);
        UpdateDetailsMeta();
        _ = UpdateDetailsPreviewAsync();
    }

    private void ClearDetails()
    {
        _detailsCts?.Cancel();
        _selectedTile = null;
        _selectedIcon = null;
        _selectedFavoriteKey = null;
        DetailsPanel.Visibility = Visibility.Collapsed;
        DetailsPlaceholder.Visibility = Visibility.Visible;
        DetailsImage.Source = null;
        if (CatalogGrid.SelectedItem is not null)
        {
            CatalogGrid.SelectedItem = null;
        }
    }

    private void UpdateFavoriteUi(IconTile tile)
    {
        var favorite = _services.Settings.IsFavorite(tile.Icon.FavoriteKey);
        tile.IsFavorite = favorite;
        FavoriteIcon.Glyph = favorite ? "\uE735" : "\uE734";
        FavoriteButtonText.Text = favorite ? "Убрать из избранного" : "В избранное";
    }

    private void UpdateDetailsMeta()
    {
        var icon = _selectedIcon;
        if (icon is null)
        {
            return;
        }

        if (CatalogService.IsNativeIcon(icon))
        {
            var fileName = string.IsNullOrWhiteSpace(icon.FilePath) ? icon.Slug : Path.GetFileName(icon.FilePath);
            DetailsMeta.Text = $"{icon.SourceDisplayName} · {fileName}";
        }
        else
        {
            DetailsMeta.Text = $"{icon.SourceDisplayName} · {Customizer.SelectedStyle.GetShortDescription(Customizer.SelectedColorHex)} · {icon.Slug}";
        }
    }

    private void OnCustomizerChanged(object? sender, EventArgs e)
    {
        if (_selectedIcon is null)
        {
            return;
        }

        UpdateDetailsMeta();
        _ = UpdateDetailsPreviewAsync();
    }

    private async Task UpdateDetailsPreviewAsync()
    {
        var icon = _selectedIcon;
        if (icon is null)
        {
            return;
        }

        var style = Customizer.SelectedStyle;
        var color = Customizer.SelectedColorHex;

        _detailsCts?.Cancel();
        var cts = new CancellationTokenSource();
        _detailsCts = cts;

        try
        {
            var image = await _services.Catalog.GetPreviewImageAsync(icon, style, color, 104, cts.Token);
            if (!cts.IsCancellationRequested && ReferenceEquals(icon, _selectedIcon))
            {
                DetailsImage.Source = image;
            }
        }
        catch (OperationCanceledException)
        {
            // Превью устарело.
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось обновить превью иконки: {ex.Message}");
        }
    }

    private void OnDetailsFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (_selectedTile is not null)
        {
            ViewModel.ToggleFavorite(_selectedTile);
        }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (_selectedIcon is null)
        {
            return;
        }

        var choice = new IconChoice(_selectedIcon, Customizer.SelectedStyle, Customizer.SelectedColorHex);
        SaveButton.IsEnabled = false;
        try
        {
            await ViewModel.SaveAsync(choice);
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Ошибка сохранения иконки", ex);
            ViewModel.ShowError("Не удалось сохранить иконку", ex.Message);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private async void OnApplyToFolderClick(object sender, RoutedEventArgs e)
    {
        if (_selectedIcon is null)
        {
            return;
        }

        await ApplyIconWithPickerAsync(_selectedIcon, Customizer.SelectedStyle, Customizer.SelectedColorHex);
    }

    private async Task ApplyIconWithPickerAsync(CatalogIcon icon, IconStyle style, string colorHex)
    {
        try
        {
            var folders = await FolderPickerHelper.PickFoldersAsync(multiple: false);
            if (folders.Count == 0)
            {
                return;
            }

            var choice = new IconChoice(icon, style, ColorHex.Normalize(colorHex));
            await ViewModel.ApplyChoiceToFolderAsync(choice, folders[0]);
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Ошибка применения иконки к папке", ex);
            ViewModel.ShowError("Не удалось применить иконку", ex.Message);
        }
    }

    // ==================== Контекстное меню по правой кнопке мыши ====================

    private void OnGridRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var tile = FindTile(e.OriginalSource);
        if (tile is null)
        {
            return;
        }

        CatalogGrid.SelectedItem = tile;
        e.Handled = true;

        var flyout = new MenuFlyout();

        var favorite = new MenuFlyoutItem
        {
            Text = _services.Settings.IsFavorite(tile.Icon.FavoriteKey) ? "Убрать из избранного" : "В избранное",
            Icon = new FontIcon
            {
                Glyph = _services.Settings.IsFavorite(tile.Icon.FavoriteKey) ? "\uE735" : "\uE734",
                FontSize = 12,
            },
        };
        favorite.Click += (_, _) => ViewModel.ToggleFavorite(tile);

        var apply = new MenuFlyoutItem
        {
            Text = "Применить к папке…",
            Icon = new FontIcon { Glyph = "\uE8B7", FontSize = 12 },
        };
        apply.Click += async (_, _) => await ApplyIconWithPickerAsync(
            tile.Icon,
            DefaultAppearance.ResolveStyle(_services.Settings.Current),
            tile.PreviewColorHex);

        flyout.Items.Add(favorite);
        flyout.Items.Add(apply);

        var path = tile.Icon.FilePath;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            var show = new MenuFlyoutItem
            {
                Text = "Показать в Проводнике",
                Icon = new FontIcon { Glyph = "\uE8B7", FontSize = 12 },
            };
            show.Click += (_, _) => ShowInExplorer(path);
            flyout.Items.Add(show);
        }

        if (ViewModel.CanRemoveIcon(tile.Icon))
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
            var remove = new MenuFlyoutItem
            {
                Text = "Удалить из библиотеки",
                Icon = new FontIcon { Glyph = "\uE74D", FontSize = 12 },
            };
            remove.Click += async (_, _) => await ConfirmAndRemoveAsync(tile.Icon);
            flyout.Items.Add(remove);
        }

        try
        {
            flyout.ShowAt(CatalogGrid, new FlyoutShowOptions { Position = e.GetPosition(CatalogGrid) });
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось открыть контекстное меню иконки: {ex.Message}");
        }
    }

    private static IconTile? FindTile(object? originalSource)
    {
        var current = originalSource as DependencyObject;
        while (current is not null)
        {
            if (current is FrameworkElement element && element.DataContext is IconTile tile)
            {
                return tile;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private void ShowInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось показать файл в Проводнике: {ex.Message}");
            ViewModel.ShowError("Не удалось открыть Проводник", ex.Message);
        }
    }

    private async Task ConfirmAndRemoveAsync(CatalogIcon icon)
    {
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Удалить иконку из библиотеки?",
                PrimaryButtonText = "Удалить",
                CloseButtonText = "Отмена",
                DefaultButton = ContentDialogButton.Close,
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = $"Иконка «{icon.Title}» будет удалена из библиотеки. Папки, где она использовалась, потеряют пользовательский значок, пока вы не выберете для них другой.",
                },
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                await ViewModel.RemoveIconAsync(icon);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось удалить иконку из библиотеки", ex);
            ViewModel.ShowError("Не удалось удалить иконку", ex.Message);
        }
    }
}
