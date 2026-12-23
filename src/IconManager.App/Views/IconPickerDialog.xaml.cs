using System.Collections.ObjectModel;
using IconManager.App.Models;
using IconManager.App.Services;
using IconManager.Core.Models;
using IconManager.Core.Services;
using IconManager.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IconManager.App.Views;

/// <summary>
/// Диалог выбора иконки из единого каталога с настройкой стиля и цвета.
/// Позволяет импортировать свой файл и выбрать любую иконку из EXE/DLL (как в стандартном выборе значка).
/// </summary>
public sealed partial class IconPickerDialog : ContentDialog
{
    private readonly AppServices _services;
    private readonly ObservableCollection<IconTile> _tiles = new();

    private CatalogIcon? _currentIcon;
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _previewCts;
    private bool _suppressSelection;

    /// <summary>Выбранная иконка (заполняется при нажатии «Выбрать»).</summary>
    public IconChoice? Result { get; private set; }

    public IconPickerDialog(
        AppServices services,
        CatalogIcon? initialIcon,
        IconStyle style,
        string colorHex,
        string? targetFolderName = null)
    {
        _services = services;
        InitializeComponent();
        IconsGrid.ItemsSource = _tiles;

        Customizer.Configure(style, ColorHex.Normalize(colorHex), initialIcon?.Hex);

        if (!string.IsNullOrWhiteSpace(targetFolderName))
        {
            HintText.Text = $"Иконка будет сохранена в библиотеку и применена к элементу «{targetFolderName}».";
            HintText.Visibility = Visibility.Visible;
        }
        else
        {
            HintText.Text = "Иконка будет сохранена в библиотеку.";
            HintText.Visibility = Visibility.Visible;
        }

        if (initialIcon is not null)
        {
            SelectIcon(initialIcon, resetColor: false);
        }

        Opened += OnDialogOpened;
    }

    private void OnDialogOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        _ = RunSearchAsync(SearchBox.Text);
    }

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            _ = RunSearchAsync(sender.Text);
        }
    }

    private void OnSearchQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        _ = RunSearchAsync(args.QueryText);
    }

    private async Task RunSearchAsync(string? query)
    {
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        var token = cts.Token;

        try
        {
            if (!string.IsNullOrWhiteSpace(query))
            {
                // Небольшая задержка, чтобы не искать на каждую букву.
                await Task.Delay(200, token);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            List<CatalogIcon> icons;
            string caption;
            if (string.IsNullOrWhiteSpace(query))
            {
                icons = _services.Catalog.GetFeaturedIcons().ToList();
                caption = _services.Catalog.HasSimpleIcons
                    ? "Все иконки одним списком: файлы библиотеки, встроенный набор и популярные бренды. Начните вводить название для поиска."
                    : "Файлы библиотеки и встроенный набор. Индекс Simple Icons ещё не загружен — обновите его в библиотеке или настройках.";
            }
            else
            {
                var results = _services.Catalog.Search(query, 121);
                var truncated = results.Count > 120;
                icons = (truncated ? results.Take(120) : results).ToList();
                caption = icons.Count == 0
                    ? "Ничего не найдено. Попробуйте другое название или синоним (например, «музыка», «документы», «github»), либо добавьте свою иконку или иконку из EXE/DLL/ярлыка."
                    : truncated
                        ? "Найдено больше 120 иконок — уточните запрос. Показаны первые 120."
                        : $"Найдено иконок: {icons.Count}";
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            ReplaceTiles(icons);
            CaptionText.Text = caption;

            var defaultStyle = DefaultAppearance.ResolveStyle(_services.Settings.Current);
            await _services.Catalog.LoadTilesAsync(_tiles, defaultStyle, 64, token);
        }
        catch (OperationCanceledException)
        {
            // Поиск изменился.
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Ошибка поиска в диалоге выбора иконки: {ex.Message}");
            CaptionText.Text = "Не удалось выполнить поиск: " + ex.Message;
        }
    }

    private void ReplaceTiles(IReadOnlyList<CatalogIcon> icons)
    {
        _suppressSelection = true;
        try
        {
            IconsGrid.SelectedItem = null;
            _tiles.Clear();
            var settings = _services.Settings.Current;
            foreach (var icon in icons)
            {
                var previewColor = CatalogService.IsNativeIcon(icon)
                    ? icon.Hex
                    : DefaultAppearance.ResolveColor(settings, icon.Hex);
                _tiles.Add(new IconTile(icon, _services.Settings.IsFavorite(icon.FavoriteKey), previewColor));
            }

            if (_currentIcon is not null)
            {
                var match = _tiles.FirstOrDefault(t => string.Equals(t.Icon.FavoriteKey, _currentIcon.FavoriteKey, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    IconsGrid.SelectedItem = match;
                    IconsGrid.ScrollIntoView(match);
                }
                else if (IsExecutableFileIcon(_currentIcon))
                {
                    // Пользователь ушёл из списка иконок EXE — сбрасываем несохранённый выбор.
                    _currentIcon = null;
                    IconTitleText.Text = "Иконка не выбрана";
                    IconMetaText.Text = "Выберите иконку из списка слева";
                    PreviewImage.Source = null;
                    Customizer.Visibility = Visibility.Visible;
                }
            }
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    private void OnGridSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection)
        {
            return;
        }

        if (IconsGrid.SelectedItem is IconTile tile)
        {
            SelectIcon(tile.Icon, resetColor: true, tile.PreviewColorHex);
        }
    }

    private void SelectIcon(CatalogIcon icon, bool resetColor, string? previewColorHex = null)
    {
        _currentIcon = icon;
        IconTitleText.Text = icon.Title;

        if (string.Equals(icon.Source, IconSources.SimpleIcons, StringComparison.OrdinalIgnoreCase))
        {
            SourceLink.NavigateUri = new Uri(icon.SimpleIconsUrl);
            SourceLink.Visibility = Visibility.Visible;
        }
        else
        {
            SourceLink.Visibility = Visibility.Collapsed;
        }

        ErrorText.Visibility = Visibility.Collapsed;

        var native = CatalogService.IsNativeIcon(icon);
        Customizer.Visibility = native ? Visibility.Collapsed : Visibility.Visible;

        if (native)
        {
            var fileName = string.IsNullOrWhiteSpace(icon.FilePath) ? icon.Slug : Path.GetFileName(icon.FilePath);
            IconMetaText.Text = $"{icon.SourceDisplayName} · {fileName}";
        }
        else
        {
            var settings = _services.Settings.Current;
            var color = resetColor
                ? (CatalogService.IsNativeIcon(icon)
                    ? icon.Hex
                    : previewColorHex ?? DefaultAppearance.ResolveColor(settings, icon.Hex))
                : Customizer.SelectedColorHex;
            // Configure вызывает SelectionChanged → OnCustomizerChanged → обновление превью и подписи.
            Customizer.Configure(Customizer.SelectedStyle, color, icon.Hex);
            UpdateMetaText();
        }

        _ = UpdatePreviewAsync();
    }

    private void UpdateMetaText()
    {
        if (_currentIcon is null)
        {
            return;
        }

        if (CatalogService.IsNativeIcon(_currentIcon))
        {
            var fileName = string.IsNullOrWhiteSpace(_currentIcon.FilePath) ? _currentIcon.Slug : Path.GetFileName(_currentIcon.FilePath);
            IconMetaText.Text = $"{_currentIcon.SourceDisplayName} · {fileName}";
        }
        else
        {
            IconMetaText.Text = $"{_currentIcon.SourceDisplayName} · #{Customizer.SelectedColorHex} · {_currentIcon.Slug}";
        }
    }

    private void OnCustomizerChanged(object? sender, EventArgs e)
    {
        if (_currentIcon is null)
        {
            return;
        }

        UpdateMetaText();
        _ = UpdatePreviewAsync();
    }

    private async Task UpdatePreviewAsync()
    {
        var icon = _currentIcon;
        if (icon is null)
        {
            return;
        }

        var style = Customizer.SelectedStyle;
        var color = Customizer.SelectedColorHex;

        _previewCts?.Cancel();
        var cts = new CancellationTokenSource();
        _previewCts = cts;

        try
        {
            var image = await _services.Catalog.GetPreviewImageAsync(icon, style, color, 112, cts.Token);
            if (!cts.IsCancellationRequested && ReferenceEquals(icon, _currentIcon))
            {
                PreviewImage.Source = image;
            }
        }
        catch (OperationCanceledException)
        {
            // Превью устарело.
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось обновить превью в диалоге: {ex.Message}");
        }
    }

    // ==================== Свои иконки и иконки из EXE/DLL ====================

    private async void OnAddFileClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = await FilePickerHelper.PickFileAsync(
                "Выберите файл иконки",
                ".ico", ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".svg");
            if (path is null)
            {
                return;
            }

            var entry = await _services.Catalog.ImportImageFileAsync(path);
            await SelectSavedEntryAsync(entry);
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось добавить иконку из файла в диалоге: {ex.Message}");
            CaptionText.Text = "Не удалось добавить иконку: " + ex.Message;
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private async void OnAddExeClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = await FilePickerHelper.PickFileAsync(
                "Выберите EXE, DLL или ярлык",
                ".exe", ".dll", ".lnk");
            if (path is null)
            {
                return;
            }

            if (!IconImportFlow.TryResolveExecutableSource(path, out var sourcePath, out var sourceLabel, out var errorTitle, out var errorMessage))
            {
                CaptionText.Text = errorTitle + ": " + errorMessage;
                return;
            }

            IReadOnlyList<ExtractedExecutableIcon> extracted;
            try
            {
                extracted = await Task.Run(() => ExecutableIconExtractor.ExtractAll(sourcePath));
            }
            catch (Exception ex)
            {
                _services.Logger.Warn($"Не удалось извлечь иконки из «{sourcePath}»: {ex.Message}");
                extracted = Array.Empty<ExtractedExecutableIcon>();
            }

            if (extracted.Count == 0)
            {
                CaptionText.Text = $"В «{Path.GetFileName(sourcePath)}» не найдено иконок, которые можно извлечь.";
                return;
            }

            _searchCts?.Cancel();
            _previewCts?.Cancel();
            SearchBox.Text = string.Empty;

            var name = Path.GetFileNameWithoutExtension(path);
            var tiles = new List<IconTile>(extracted.Count);
            foreach (var item in extracted)
            {
                var icon = new CatalogIcon
                {
                    Source = IconSources.Executable,
                    Slug = $"{name}-{item.Index}".ToLowerInvariant(),
                    Title = item.Index == 0 ? name : $"{name} ({item.Index + 1})",
                    Hex = ColorHex.Default,
                    FilePath = sourcePath,
                    IconIndex = item.Index,
                };

                var preview = await BitmapHelper.FromBytesAsync(item.Png);
                tiles.Add(new IconTile(icon) { Preview = preview });
            }

            _suppressSelection = true;
            try
            {
                IconsGrid.SelectedItem = null;
                _tiles.Clear();
                foreach (var tile in tiles)
                {
                    _tiles.Add(tile);
                }
            }
            finally
            {
                _suppressSelection = false;
            }

            CaptionText.Text = $"Иконки из «{sourceLabel ?? Path.GetFileName(sourcePath)}»: {tiles.Count}. Выберите нужную — она сохранится в библиотеку.";
            HighlightTile(tiles[0]);
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось показать иконки EXE/DLL/ярлыка в диалоге: {ex.Message}");
            CaptionText.Text = "Не удалось прочитать иконки файла: " + ex.Message;
        }
    }

    private async Task SelectSavedEntryAsync(LibraryEntry entry)
    {
        var key = LibraryIcon.MakeFavoriteKey(entry.IcoFile);

        SearchBox.Text = string.Empty;
        await RunSearchAsync(null);
        var tile = _tiles.FirstOrDefault(t =>
            string.Equals(t.Icon.FavoriteKey, key, StringComparison.OrdinalIgnoreCase));

        if (tile is null)
        {
            SearchBox.Text = entry.Title;
            await RunSearchAsync(entry.Title);
            tile = _tiles.FirstOrDefault(t =>
                string.Equals(t.Icon.FavoriteKey, key, StringComparison.OrdinalIgnoreCase));
        }

        if (tile is not null)
        {
            HighlightTile(tile);
        }
    }

    private void HighlightTile(IconTile tile)
    {
        _suppressSelection = true;
        try
        {
            IconsGrid.SelectedItem = tile;
            IconsGrid.ScrollIntoView(tile);
        }
        finally
        {
            _suppressSelection = false;
        }

        SelectIcon(tile.Icon, resetColor: true, tile.PreviewColorHex);
    }

    private static bool IsExecutableFileIcon(CatalogIcon icon)
    {
        if (string.IsNullOrWhiteSpace(icon.FilePath))
        {
            return false;
        }

        var extension = Path.GetExtension(icon.FilePath);
        return string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(extension, ".dll", StringComparison.OrdinalIgnoreCase);
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (_currentIcon is null)
        {
            args.Cancel = true;
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        Result = new IconChoice(_currentIcon, Customizer.SelectedStyle, ColorHex.Normalize(Customizer.SelectedColorHex));
    }
}
