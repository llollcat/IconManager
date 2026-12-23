using CommunityToolkit.Mvvm.ComponentModel;
using IconManager.App.Models;
using IconManager.App.Services;
using IconManager.Core.Models;
using IconManager.Core.Services;
using IconManager.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IconManager.App.ViewModels;

/// <summary>ViewModel страницы «Настройки».</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private bool _suppress;

    public IReadOnlyList<string> StyleOptions { get; } =
    [
        "Плитка — белый глиф на цветной подложке",
        "Глиф в цвете — на прозрачном фоне",
    ];

    public IReadOnlyList<string> ColorModeOptions { get; } =
    [
        "Фирменный цвет иконки (как в каталоге)",
        "Выбранный цвет",
        "Случайный цвет из палитры",
    ];

    public System.Collections.ObjectModel.ObservableCollection<ColorChipOption> ColorChips { get; } = new();

    [ObservableProperty]
    private bool _contextMenuEnabled = true;

    [ObservableProperty]
    private string _libraryPath = string.Empty;

    [ObservableProperty]
    private int _defaultStyleIndex;

    [ObservableProperty]
    private int _defaultColorModeIndex;

    [ObservableProperty]
    private string _syncStatusText = string.Empty;

    [ObservableProperty]
    private string _bundledInfoText = string.Empty;

    [ObservableProperty]
    private string _syncButtonText = "Обновить индекс";

    [ObservableProperty]
    private bool _canSync = true;

    [ObservableProperty]
    private bool _isSyncing;

    [ObservableProperty]
    private bool _isRepairing;

    [ObservableProperty]
    private bool _canRepair = true;

    [ObservableProperty]
    private string _repairStatusText = string.Empty;

    [ObservableProperty]
    private Visibility _repairVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private string _logFilePath = string.Empty;

    [ObservableProperty]
    private string _settingsDirectory = string.Empty;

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

    public SettingsViewModel(AppServices services)
    {
        _services = services;
        Refresh();
    }

    /// <summary>Перечитывает текущие значения из сервисов.</summary>
    public void Refresh()
    {
        _suppress = true;
        try
        {
            var settings = _services.Settings.Current;
            ContextMenuEnabled = settings.ContextMenuEnabled;
            LibraryPath = _services.Library.LibraryPath;
            DefaultStyleIndex = DefaultAppearance.ResolveStyle(settings) == IconStyle.Glyph ? 1 : 0;
            DefaultColorModeIndex = (int)DefaultAppearance.ResolveColorMode(settings);
            RebuildColorChips(settings.DefaultColorHex);
            LogFilePath = _services.Logger.LogFilePath;
            SettingsDirectory = _services.Paths.RootDirectory;
            BundledInfoText = $"{_services.Catalog.BundledIcons.Count} иконок";
            RefreshSyncStateCore();
        }
        finally
        {
            _suppress = false;
        }
    }

    partial void OnContextMenuEnabledChanged(bool value)
    {
        if (_suppress)
        {
            return;
        }

        try
        {
            _services.ContextMenu.Sync(_services.ExePath, value);
            _services.Settings.Update(s => s.ContextMenuEnabled = value);
            if (value)
            {
                ShowInfo(
                    InfoBarSeverity.Success,
                    "Пункт «Изменить иконки…» включён",
                    "Он появился в контекстном меню папок и ярлыков. Если Проводник не показывает его сразу, перезапустите Проводник.");
            }
            else
            {
                ShowInfo(InfoBarSeverity.Informational, "Пункт «Изменить иконки…» выключен", "Пункт удалён из контекстного меню папок и ярлыков.");
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось изменить пункт контекстного меню", ex);
            _suppress = true;
            ContextMenuEnabled = !value;
            _suppress = false;
            ShowInfo(InfoBarSeverity.Error, "Не удалось изменить контекстное меню", ex.Message);
        }
    }

    partial void OnDefaultStyleIndexChanged(int value)
    {
        if (_suppress)
        {
            return;
        }

        var style = value == 1 ? IconStyle.Glyph : IconStyle.Tile;
        try
        {
            _services.Settings.Update(s => s.DefaultStyle = style);
            ShowInfo(
                InfoBarSeverity.Success,
                "Стиль по умолчанию сохранён",
                style == IconStyle.Tile
                    ? "Новые иконки в подборе и каталоге будут в виде плитки — белый глиф на цветной подложке."
                    : "Новые иконки в подборе и каталоге будут в виде цветного глифа на прозрачном фоне.");
        }
        catch (Exception ex)
        {
            ShowInfo(InfoBarSeverity.Error, "Не удалось сохранить стиль", ex.Message);
        }
    }

    partial void OnDefaultColorModeIndexChanged(int value)
    {
        if (_suppress)
        {
            return;
        }

        var mode = value switch
        {
            1 => DefaultColorMode.Selected,
            2 => DefaultColorMode.Random,
            _ => DefaultColorMode.Brand,
        };

        try
        {
            _services.Settings.Update(s => s.DefaultColorMode = mode);
            var message = mode switch
            {
                DefaultColorMode.Selected => $"Новые иконки будут окрашиваться в выбранный цвет #{_services.Settings.Current.DefaultColorHex}.",
                DefaultColorMode.Random => "Каждая новая иконка получит случайный цвет из палитры.",
                _ => "Новые иконки сохранят фирменный цвет из каталога.",
            };
            ShowInfo(InfoBarSeverity.Success, "Режим цвета по умолчанию сохранён", message);
        }
        catch (Exception ex)
        {
            ShowInfo(InfoBarSeverity.Error, "Не удалось сохранить режим цвета", ex.Message);
        }
    }

    /// <summary>Выбирает фиксированный цвет по умолчанию и включает режим «Выбранный цвет».</summary>
    public void SelectDefaultColor(string hex)
    {
        var color = ColorHex.Normalize(hex);
        try
        {
            _services.Settings.Update(s =>
            {
                s.DefaultColorMode = DefaultColorMode.Selected;
                s.DefaultColorHex = color;
            });

            _suppress = true;
            try
            {
                DefaultColorModeIndex = (int)DefaultColorMode.Selected;
            }
            finally
            {
                _suppress = false;
            }

            foreach (var chip in ColorChips)
            {
                chip.IsSelected = string.Equals(chip.Hex, color, StringComparison.OrdinalIgnoreCase);
            }

            ShowInfo(InfoBarSeverity.Success, "Цвет по умолчанию сохранён", $"Новые иконки будут окрашиваться в #{color}.");
        }
        catch (Exception ex)
        {
            ShowInfo(InfoBarSeverity.Error, "Не удалось сохранить цвет", ex.Message);
        }
    }

    private void RebuildColorChips(string? selectedHex)
    {
        var normalized = ColorHex.Normalize(selectedHex);
        ColorChips.Clear();
        foreach (var hex in ColorHex.Palette)
        {
            ColorChips.Add(new ColorChipOption(hex)
            {
                IsSelected = string.Equals(hex, normalized, StringComparison.OrdinalIgnoreCase),
            });
        }

        if (!ColorChips.Any(c => c.IsSelected))
        {
            ColorChips.Insert(0, new ColorChipOption(normalized) { IsSelected = true });
        }
    }

    /// <summary>Переносит библиотеку в новую папку и обновляет настройки.</summary>
    public async Task MoveLibraryAsync(string newPath)
    {
        try
        {
            var result = await Task.Run(() => _services.Library.MoveTo(newPath));
            _services.LastLibraryMoveFrom = result.OldPath;
            _services.Settings.Update(s => s.LibraryPath = _services.Library.LibraryPath);
            _services.Catalog.ReloadLibrary();
            Refresh();

            ShowInfo(
                InfoBarSeverity.Success,
                "Библиотека перенесена",
                $"Перенесено файлов .ico: {result.MovedIcons}, .svg: {result.MovedSvg}. Новый путь: {result.NewPath}",
                "Уже применённые к папкам иконки ссылаются на старый путь. Нажмите «Исправить иконки в папке…» и выберите папку, в которой нужно обновить значки.");
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось перенести библиотеку", ex);
            Refresh();
            ShowInfo(InfoBarSeverity.Error, "Не удалось перенести библиотеку", ex.Message);
        }
    }

    /// <summary>Синхронизирует индекс Simple Icons из интернета.</summary>
    public async Task SyncIndexAsync()
    {
        if (IsSyncing)
        {
            return;
        }

        IsSyncing = true;
        CanSync = false;
        SyncButtonText = "Обновление…";
        try
        {
            var count = await _services.Catalog.SyncSimpleIconsAsync();
            RefreshSyncStateCore();
            var source = string.IsNullOrWhiteSpace(_services.Catalog.LastSyncSource)
                ? string.Empty
                : $" Источник: {_services.Catalog.LastSyncSource}.";
            ShowInfo(InfoBarSeverity.Success, "Индекс Simple Icons обновлён", $"Загружено иконок: {count}.{source} Поиск и подбор сразу используют обновлённый каталог.");
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось обновить индекс Simple Icons: {ex.Message}");
            RefreshSyncStateCore();
            ShowInfo(
                InfoBarSeverity.Error,
                "Не удалось обновить индекс Simple Icons",
                "Проверьте подключение к интернету. Встроенные и свои иконки, а также ранее загруженный индекс продолжают работать.",
                _services.Catalog.LastSyncError ?? ex.Message);
        }
        finally
        {
            IsSyncing = false;
            CanSync = true;
            SyncButtonText = "Обновить индекс";
        }
    }

    /// <summary>Запускает рекурсивную починку устаревших путей к иконкам в дереве папок.</summary>
    public async Task RepairAsync(string rootFolder)
    {
        if (IsRepairing)
        {
            return;
        }

        IsRepairing = true;
        CanRepair = false;
        RepairVisibility = Visibility.Visible;
        RepairStatusText = "Сканирование папок…";
        CloseInfo();

        try
        {
            var oldRoot = _services.LastLibraryMoveFrom;
            var newRoot = _services.Library.LibraryPath;
            var iconsDirectory = _services.Library.IconsDirectory;

            var progress = new Progress<RepairProgress>(p =>
            {
                RepairStatusText = $"Проверено папок: {p.Visited} · с desktop.ini: {p.WithIni} · исправлено: {p.Repaired} · без изменений: {p.Unchanged} · не найден файл: {p.Missing} · ошибок: {p.Errors}";
            });

            var report = await Task.Run(() => _services.FolderIcons.RepairTree(rootFolder, oldRoot, newRoot, iconsDirectory, progress));

            var details = report.Details.Count == 0
                ? string.Empty
                : string.Join("\n", report.Details.Take(15)) + (report.Details.Count > 15 ? $"\n…и ещё {report.Details.Count - 15}" : string.Empty);

            var summary = $"Проверено папок: {report.Visited}, с desktop.ini: {report.WithIni}, исправлено: {report.Repaired}, без изменений: {report.Unchanged}, файл иконки не найден: {report.Missing}, ошибок: {report.Errors}.";

            if (report.WithIni == 0)
            {
                ShowInfo(InfoBarSeverity.Informational, "Починка не требуется", $"Папок с пользовательскими иконками (desktop.ini) не найдено. {summary}");
            }
            else if (report.Repaired == 0 && report.Missing == 0 && report.Errors == 0)
            {
                ShowInfo(InfoBarSeverity.Success, "Все пути к иконкам актуальны", summary);
            }
            else if (report.Missing == 0 && report.Errors == 0)
            {
                ShowInfo(InfoBarSeverity.Success, "Починка завершена", summary, details);
            }
            else
            {
                ShowInfo(InfoBarSeverity.Warning, "Починка завершена, есть проблемы", summary, details);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось выполнить починку иконок", ex);
            ShowInfo(InfoBarSeverity.Error, "Не удалось выполнить починку", ex.Message);
        }
        finally
        {
            IsRepairing = false;
            CanRepair = true;
            RepairVisibility = Visibility.Collapsed;
            RepairStatusText = string.Empty;
        }
    }

    private void RefreshSyncStateCore()
    {
        BundledInfoText = $"{_services.Catalog.BundledIcons.Count} иконок · папка default библиотеки";
        var syncedAt = _services.Settings.Current.SimpleIconsIndexSyncedAt;
        var siCount = _services.Catalog.SimpleIconsIcons.Count;
        var source = string.IsNullOrWhiteSpace(_services.Catalog.LastSyncSource)
            ? string.Empty
            : $" · источник: {_services.Catalog.LastSyncSource}";
        var error = _services.Catalog.LastSyncError;
        var errorSuffix = string.IsNullOrWhiteSpace(error)
            ? string.Empty
            : $" · последняя ошибка: {error.Replace('\r', ' ').Replace('\n', ' ')}";
        SyncStatusText = syncedAt is null
            ? $"Индекс ещё не загружался · всего в каталоге: {_services.Catalog.TotalCount} иконок{errorSuffix}"
            : $"Последнее обновление: {syncedAt.Value.LocalDateTime:dd.MM.yyyy HH:mm} · иконок Simple Icons: {siCount} · всего в каталоге: {_services.Catalog.TotalCount}{source}{errorSuffix}";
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

    public void CloseInfo() => IsInfoOpen = false;
}
