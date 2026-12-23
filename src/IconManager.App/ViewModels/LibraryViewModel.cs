using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using IconManager.App.Models;
using IconManager.App.Services;
using IconManager.Core.Models;
using IconManager.Core.Services;
using IconManager.Windows;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IconManager.App.ViewModels;

/// <summary>
/// ViewModel единого каталога «Библиотека иконок»: все иконки одним списком
/// (файлы библиотеки, включая default и пользовательские подпапки, встроенный набор и Simple Icons),
/// избранное показывается вверху, есть поиск, импорт своих иконок/иконок из EXE и применение к папкам.
/// </summary>
public sealed partial class LibraryViewModel : ObservableObject
{
    private const int MaxVisibleIcons = 120;
    private const int PreviewSize = 80;

    private readonly AppServices _services;
    private readonly DispatcherQueue _dispatcher;
    private CancellationTokenSource? _previewCts;
    private string? _lastQuery;
    private IconStyle _lastDefaultStyle;
    private DefaultColorMode _lastDefaultColorMode;
    private string _lastDefaultColorHex = ColorHex.Default;

    public ObservableCollection<IconTile> Tiles { get; } = new();

    /// <summary>Возникает после перестройки списка плиток (для восстановления выбранной иконки в UI).</summary>
    public event Action? ViewRefreshed;

    [ObservableProperty]
    private string _resultCaption = string.Empty;

    [ObservableProperty]
    private string _libraryPathText = string.Empty;

    // Уведомление о проблеме синхронизации каталога Simple Icons (отдельно от общих сообщений).
    [ObservableProperty]
    private bool _isSyncIssueOpen;

    [ObservableProperty]
    private InfoBarSeverity _syncIssueSeverity = InfoBarSeverity.Warning;

    [ObservableProperty]
    private string _syncIssueTitle = string.Empty;

    [ObservableProperty]
    private string _syncIssueMessage = string.Empty;

    [ObservableProperty]
    private string _syncIssueDetails = string.Empty;

    [ObservableProperty]
    private Visibility _syncIssueDetailsVisibility = Visibility.Collapsed;

    // Общие сообщения страницы.
    [ObservableProperty]
    private bool _isInfoOpen;

    [ObservableProperty]
    private InfoBarSeverity _infoSeverity;

    [ObservableProperty]
    private string _infoTitle = string.Empty;

    [ObservableProperty]
    private string _infoMessage = string.Empty;

    [ObservableProperty]
    private string _infoDetails = string.Empty;

    [ObservableProperty]
    private Visibility _infoDetailsVisibility = Visibility.Collapsed;

    public LibraryViewModel(AppServices services)
    {
        _services = services;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _services.Catalog.CatalogChanged += OnCatalogChanged;
        var initial = _services.Settings.Current;
        _lastDefaultStyle = DefaultAppearance.ResolveStyle(initial);
        _lastDefaultColorMode = DefaultAppearance.ResolveColorMode(initial);
        _lastDefaultColorHex = ColorHex.Normalize(initial.DefaultColorHex);
        _services.Settings.Changed += OnSettingsChanged;
    }

    private void OnSettingsChanged(AppSettings settings)
    {
        var style = DefaultAppearance.ResolveStyle(settings);
        var colorMode = DefaultAppearance.ResolveColorMode(settings);
        var colorHex = ColorHex.Normalize(settings.DefaultColorHex);
        if (style == _lastDefaultStyle && colorMode == _lastDefaultColorMode && colorHex == _lastDefaultColorHex)
        {
            return;
        }

        _lastDefaultStyle = style;
        _lastDefaultColorMode = colorMode;
        _lastDefaultColorHex = colorHex;

        if (_dispatcher is null)
        {
            return;
        }

        if (_dispatcher.HasThreadAccess)
        {
            RefreshCurrentView();
        }
        else
        {
            _dispatcher.TryEnqueue(RefreshCurrentView);
        }
    }

    private void OnCatalogChanged()
    {
        if (_dispatcher is null)
        {
            return;
        }

        if (_dispatcher.HasThreadAccess)
        {
            RefreshCurrentView();
        }
        else
        {
            _dispatcher.TryEnqueue(RefreshCurrentView);
        }
    }

    /// <summary>Начальная загрузка каталога (после материализации default-иконок и индексации библиотеки).</summary>
    public Task InitializeAsync()
    {
        _services.Catalog.ReloadLibrary();
        LibraryPathText = $"Библиотека: {_services.Library.LibraryPath}";
        UpdateSyncIssue();
        RefreshCurrentView();
        return Task.CompletedTask;
    }

    /// <summary>Пересканирует папку библиотеки (включая пользовательские подпапки) и обновляет список.</summary>
    public void RefreshLibrary()
    {
        _services.Catalog.ReloadLibrary();
        LibraryPathText = $"Библиотека: {_services.Library.LibraryPath}";
        UpdateSyncIssue();
    }

    /// <summary>Перечитывает текущий вид (поиск или список по умолчанию) без сброса запроса.</summary>
    public void RefreshCurrentView()
    {
        if (string.IsNullOrWhiteSpace(_lastQuery))
        {
            ShowFeatured();
        }
        else
        {
            Search(_lastQuery);
        }
    }

    public void Search(string? query)
    {
        _lastQuery = query;
        if (string.IsNullOrWhiteSpace(query))
        {
            ShowFeatured();
            return;
        }

        var results = _services.Catalog.Search(query, MaxVisibleIcons * 2);
        var ordered = OrderFavoritesFirst(results, out var favorites);
        var truncated = ordered.Count > MaxVisibleIcons;
        var icons = truncated ? ordered.Take(MaxVisibleIcons).ToList() : ordered;
        ShowIcons(
            icons,
            truncated
                ? $"Найдено больше {MaxVisibleIcons} иконок — уточните запрос. Показаны первые {MaxVisibleIcons}."
                : favorites > 0
                    ? $"Найдено иконок: {icons.Count} · в избранном: {favorites}"
                    : $"Найдено иконок: {icons.Count}");
    }

    private void ShowFeatured()
    {
        _lastQuery = null;
        var featured = _services.Catalog.GetFeaturedIcons();
        var ordered = OrderFavoritesFirst(featured, out var favorites);
        var truncated = ordered.Count > MaxVisibleIcons;
        var icons = truncated ? ordered.Take(MaxVisibleIcons).ToList() : ordered;

        var caption = _services.Catalog.HasSimpleIcons
            ? "Все иконки одним списком: файлы библиотеки (включая default и ваши папки), встроенный набор и Simple Icons. Избранное — вверху; начните вводить название для поиска."
            : "Все иконки одним списком. Индекс Simple Icons ещё не загружен — обновите его в меню «+» или в настройках; встроенные и свои иконки доступны.";
        if (favorites > 0)
        {
            caption += $" В избранном: {favorites}.";
        }

        if (truncated)
        {
            caption += $" Показаны первые {MaxVisibleIcons} из {ordered.Count}.";
        }

        ShowIcons(icons, caption);
    }

    /// <summary>Сортирует избранное в начало (в порядке списка избранного), остальные сохраняют исходный порядок.</summary>
    private List<CatalogIcon> OrderFavoritesFirst(IEnumerable<CatalogIcon> icons, out int favoritesCount)
    {
        var list = icons.ToList();
        var favoriteOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var favorites = _services.Settings.Current.Favorites;
        for (var i = 0; i < favorites.Count; i++)
        {
            favoriteOrder.TryAdd(favorites[i], i);
        }

        var favoriteIcons = new List<CatalogIcon>();
        var otherIcons = new List<CatalogIcon>();
        foreach (var icon in list)
        {
            if (favoriteOrder.ContainsKey(icon.FavoriteKey))
            {
                favoriteIcons.Add(icon);
            }
            else
            {
                otherIcons.Add(icon);
            }
        }

        favoriteIcons.Sort((a, b) =>
        {
            var rankA = favoriteOrder.TryGetValue(a.FavoriteKey, out var ra) ? ra : int.MaxValue;
            var rankB = favoriteOrder.TryGetValue(b.FavoriteKey, out var rb) ? rb : int.MaxValue;
            return rankA.CompareTo(rankB);
        });

        favoritesCount = favoriteIcons.Count;
        favoriteIcons.AddRange(otherIcons);
        return favoriteIcons;
    }

    private void ShowIcons(IEnumerable<CatalogIcon> icons, string caption)
    {
        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        var token = _previewCts.Token;

        Tiles.Clear();
        var list = icons.Take(MaxVisibleIcons).ToList();
        var settings = _services.Settings.Current;
        var style = DefaultAppearance.ResolveStyle(settings);
        foreach (var icon in list)
        {
            var previewColor = CatalogService.IsNativeIcon(icon)
                ? icon.Hex
                : DefaultAppearance.ResolveColor(settings, icon.Hex);
            Tiles.Add(new IconTile(icon, _services.Settings.IsFavorite(icon.FavoriteKey), previewColor));
        }

        ResultCaption = caption;
        _ = _services.Catalog.LoadTilesAsync(Tiles.ToList(), style, PreviewSize, token);
        ViewRefreshed?.Invoke();
    }

    /// <summary>Добавляет иконку в избранное или убирает её. Избранное всегда показывается вверху списка.</summary>
    public bool ToggleFavorite(IconTile tile)
    {
        var isFavorite = _services.Settings.ToggleFavorite(tile.Icon.FavoriteKey);
        tile.IsFavorite = isFavorite;
        RefreshCurrentView();
        return isFavorite;
    }

    /// <summary>Скачивает свежий индекс Simple Icons (с резервными источниками) и обновляет каталог.</summary>
    public async Task SyncAsync()
    {
        try
        {
            var count = await _services.Catalog.SyncSimpleIconsAsync();
            UpdateSyncIssue();
            var source = string.IsNullOrWhiteSpace(_services.Catalog.LastSyncSource)
                ? string.Empty
                : $" Источник: {_services.Catalog.LastSyncSource}.";
            if (count > 0)
            {
                ShowInfo(InfoBarSeverity.Success, "Каталог иконок обновлён", $"Загружено иконок Simple Icons: {count}.{source}");
            }
            else
            {
                ShowInfo(
                    InfoBarSeverity.Error,
                    "Не удалось обновить каталог иконок",
                    "Ни один источник не ответил. Встроенные и свои иконки продолжают работать.",
                    _services.Catalog.LastSyncError ?? string.Empty);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось обновить индекс Simple Icons: {ex.Message}");
            UpdateSyncIssue();
            ShowInfo(
                InfoBarSeverity.Error,
                "Не удалось обновить каталог иконок",
                "Проверьте подключение к интернету. Встроенные, свои и ранее загруженные иконки продолжают работать.",
                _services.Catalog.LastSyncError ?? ex.Message);
        }
    }

    /// <summary>Сохраняет выбранную иконку каталога (в выбранном стиле и цвете) в библиотеку.</summary>
    public async Task<PreparedIcon?> SaveAsync(IconChoice choice)
    {
        try
        {
            var prepared = await _services.Catalog.PrepareLibraryIconAsync(choice.Icon, choice.Style, choice.NormalizedColorHex);
            _services.Catalog.ReloadLibrary();
            ShowInfo(InfoBarSeverity.Success, "Иконка сохранена в библиотеку", $"{prepared.Title} · {prepared.DisplayPath}");
            return prepared;
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось сохранить иконку в библиотеку", ex);
            ShowInfo(InfoBarSeverity.Error, "Не удалось сохранить иконку", ex.Message);
            return null;
        }
    }

    /// <summary>Готовит иконку (при необходимости сохраняет в библиотеку) и применяет её к папке.</summary>
    public async Task<bool> ApplyChoiceToFolderAsync(IconChoice choice, string folderPath)
    {
        try
        {
            var full = FolderGuard.NormalizeFolderPath(folderPath);
            var guard = _services.FolderIcons.CheckFolder(full);
            if (!guard.CanModify)
            {
                ShowInfo(InfoBarSeverity.Warning, "Папка не изменена", guard.BlockReason ?? "Изменение иконки этой папки невозможно.");
                return false;
            }

            var prepared = await _services.Catalog.PrepareLibraryIconAsync(choice.Icon, choice.Style, choice.NormalizedColorHex);
            _services.Catalog.ReloadLibrary();
            var icoPath = prepared.IcoPath;
            await Task.Run(() => _services.FolderIcons.ApplyIcon(full, icoPath, 0));

            var folderName = SuggestionEngine.GetFolderDisplayName(full);
            if (!string.IsNullOrWhiteSpace(guard.Warning))
            {
                ShowInfo(InfoBarSeverity.Warning, $"Иконка применена к «{folderName}»", guard.Warning);
            }
            else
            {
                ShowInfo(InfoBarSeverity.Success, $"Иконка применена к «{folderName}»", $"{prepared.Title} · {prepared.DisplayPath}");
            }

            return true;
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось применить иконку к «{folderPath}»: {ex.Message}");
            ShowInfo(InfoBarSeverity.Error, "Не удалось применить иконку", ex.Message);
            return false;
        }
    }

    /// <summary>Можно ли удалить иконку из библиотеки (файлы default защищены).</summary>
    public bool CanRemoveIcon(CatalogIcon icon) => _services.Catalog.CanRemoveIcon(icon);

    /// <summary>Удаляет свою иконку или файл .ico из библиотеки.</summary>
    public async Task<bool> RemoveIconAsync(CatalogIcon icon)
    {
        try
        {
            var removed = await _services.Catalog.RemoveIconAsync(icon);
            if (removed)
            {
                ShowInfo(InfoBarSeverity.Success, "Иконка удалена из библиотеки", icon.Title);
            }
            else
            {
                ShowInfo(InfoBarSeverity.Warning, "Иконку нельзя удалить", "Файл не найден или относится к иконкам по умолчанию (папка default).");
            }

            return removed;
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось удалить иконку из библиотеки", ex);
            ShowInfo(InfoBarSeverity.Error, "Не удалось удалить иконку", ex.Message);
            return false;
        }
    }

    private void UpdateSyncIssue()
    {
        var error = _services.Catalog.LastSyncError;
        if (string.IsNullOrWhiteSpace(error))
        {
            IsSyncIssueOpen = false;
            SyncIssueDetailsVisibility = Visibility.Collapsed;
            return;
        }

        var hasIndex = _services.Catalog.HasSimpleIcons;
        SyncIssueSeverity = hasIndex ? InfoBarSeverity.Warning : InfoBarSeverity.Error;
        SyncIssueTitle = hasIndex ? "Каталог Simple Icons не обновлён" : "Не удалось загрузить каталог Simple Icons";
        SyncIssueMessage = hasIndex
            ? "Поиск по брендам работает по сохранённому индексу. Проверьте подключение и повторите обновление."
            : "Поиск по каталогу брендов сейчас недоступен. Встроенные и свои иконки работают; повторите обновление позже.";
        SyncIssueDetails = error;
        SyncIssueDetailsVisibility = Visibility.Visible;
        IsSyncIssueOpen = true;
    }

    public void ShowError(string title, string message) => ShowInfo(InfoBarSeverity.Error, title, message);

    public void ShowInfo(InfoBarSeverity severity, string title, string message, string details = "")
    {
        InfoSeverity = severity;
        InfoTitle = title;
        InfoMessage = message;
        InfoDetails = details;
        InfoDetailsVisibility = string.IsNullOrEmpty(details) ? Visibility.Collapsed : Visibility.Visible;
        IsInfoOpen = true;
    }
}
