using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using IconManager.App.Models;
using IconManager.App.Services;
using IconManager.Core.Models;
using IconManager.Core.Services;
using IconManager.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media.Imaging;

namespace IconManager.App.ViewModels;

/// <summary>ViewModel страницы «Подбор»: список папок и ярлыков, фильтр, подтверждение и применение иконок.</summary>
public sealed partial class SuggestionViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly SuggestionRowGroup _pendingGroup = new();
    private readonly SuggestionRowGroup _appliedGroup = new(
        "Обработанные",
        "Уже применённые иконки — их можно изменить, подтвердить и применить снова.",
        isAppliedGroup: true);

    public ObservableCollection<FolderSuggestionRow> Rows { get; } = new();

    /// <summary>Группы для ListView: сначала обычные строки, затем отдельный раздел «Обработанные» внизу.</summary>
    public ObservableCollection<SuggestionRowGroup> Groups { get; } = new();

    /// <summary>Источник для сгруппированного списка строк (для привязки ListView).</summary>
    public CollectionViewSource GroupedRows { get; }

    public IReadOnlyList<string> FilterOptions { get; } = ["Все", "К подтверждению", "Подтверждённые", "Пропущенные"];

    [ObservableProperty]
    private int _selectedFilterIndex;

    [ObservableProperty]
    private bool _isApplying;

    [ObservableProperty]
    private double _applyProgress;

    [ObservableProperty]
    private double _applyMaximum = 1;

    [ObservableProperty]
    private string _applyStatusText = string.Empty;

    [ObservableProperty]
    private Visibility _progressVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private Visibility _idleVisibility = Visibility.Visible;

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

    [ObservableProperty]
    private string _counterText = string.Empty;

    [ObservableProperty]
    private string _applyButtonText = "Применить подтверждённые (0)";

    [ObservableProperty]
    private bool _canApply;

    [ObservableProperty]
    private Visibility _emptyVisibility = Visibility.Visible;

    [ObservableProperty]
    private Visibility _listVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private Visibility _toolbarVisibility = Visibility.Collapsed;

    public SuggestionViewModel(AppServices services)
    {
        _services = services;
        GroupedRows = new CollectionViewSource
        {
            IsSourceGrouped = true,
            Source = Groups,
        };
    }

    partial void OnSelectedFilterIndexChanged(int value)
    {
        RebuildFilter();
    }

    /// <summary>Добавляет папки и ярлыки (.lnk) в список: проверка особых папок, сканирование сигналов, подбор иконки, предпросмотр.</summary>
    public async Task AddFoldersAsync(IEnumerable<string> folders)
    {
        var skipped = new List<string>();
        var added = 0;
        var updated = 0;

        foreach (var raw in folders)
        {
            if (string.IsNullOrWhiteSpace(raw) || RecycleBin.IsRecycleBinPath(raw))
            {
                continue;
            }

            string full;
            try
            {
                full = FolderGuard.NormalizeFolderPath(raw);
            }
            catch
            {
                continue;
            }

            var existing = Rows.FirstOrDefault(r => string.Equals(r.FolderPath, full, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                var (existingText, existingTip) = GetCurrentIconInfo(full, existing.IsShortcut);
                var refreshedGuard = existing.IsShortcut
                    ? FolderGuard.CheckShortcut(full)
                    : _services.FolderIcons.CheckFolder(full);
                existing.RefreshFromDisk(existingText, existingTip, refreshedGuard.Warning);
                if (!MatchesFilter(existing))
                {
                    // Показываем элемент, чтобы повторное добавление из контекстного меню дало видимую реакцию.
                    SelectedFilterIndex = 0;
                }

                updated++;
                continue;
            }

            var isShortcut = ShortcutService.IsShortcutPath(full);
            if (!isShortcut && !Directory.Exists(full))
            {
                skipped.Add($"{full} — папка не найдена");
                continue;
            }

            if (isShortcut && !File.Exists(full))
            {
                skipped.Add($"{full} — ярлык не найден");
                continue;
            }

            var displayName = isShortcut
                ? Path.GetFileNameWithoutExtension(full)
                : SuggestionEngine.GetFolderDisplayName(full);

            var guard = isShortcut
                ? FolderGuard.CheckShortcut(full)
                : _services.FolderIcons.CheckFolder(full);
            if (!guard.CanModify)
            {
                skipped.Add($"{displayName}: {guard.BlockReason}");
                continue;
            }

            string? shortcutTarget = null;
            SuggestionResult suggestion;
            try
            {
                if (isShortcut)
                {
                    shortcutTarget = await Task.Run(() => ShortcutService.TryResolveTarget(full));
                    suggestion = await SuggestForShortcutAsync(displayName, shortcutTarget);
                }
                else
                {
                    var engine = _services.Engine;
                    suggestion = await Task.Run(() =>
                    {
                        var signals = FolderSignalScanner.Scan(full, ShortcutService.TryResolveTarget);
                        return engine.SuggestForName(displayName, signals);
                    });
                }
            }
            catch (Exception ex)
            {
                _services.Logger.Warn($"Не удалось просканировать «{full}»: {ex.Message}");
                suggestion = _services.Engine.SuggestForName(displayName);
            }

            var icon = suggestion.Icon;

            // Если внутри папки или у цели ярлыка есть EXE/DLL — предлагаем взять иконку прямо из него.
            if (!string.IsNullOrWhiteSpace(suggestion.ExecutablePath))
            {
                var executablePath = suggestion.ExecutablePath!;
                var executableName = Path.GetFileNameWithoutExtension(executablePath);
                var baseSlug = $"{executableName}-{suggestion.ExecutableIconIndex}".ToLowerInvariant();
                icon = new CatalogIcon
                {
                    Source = IconSources.Executable,
                    Slug = baseSlug,
                    Title = executableName,
                    Hex = ColorHex.Default,
                    FilePath = executablePath,
                    IconIndex = suggestion.ExecutableIconIndex,
                };
                suggestion = suggestion with { Icon = icon };
            }

            var settings = _services.Settings.Current;
            var style = DefaultAppearance.ResolveStyle(settings);
            var color = icon is null
                ? ColorHex.Default
                : DefaultAppearance.ResolveColor(settings, icon.Hex);
            BitmapImage? preview = null;
            if (icon is not null)
            {
                preview = await _services.Catalog.GetPreviewImageAsync(icon, style, color, 96);
            }

            var (currentText, currentTip) = GetCurrentIconInfo(full, isShortcut);
            var row = new FolderSuggestionRow(this, full, guard, suggestion, style, color, preview, currentText, currentTip, isShortcut, shortcutTarget);
            Rows.Add(row);
            AddRowToGroup(row);

            added++;
        }

        UpdateState();

        if (updated > 0)
        {
            _services.Logger.Info($"Обновлено уже добавленных элементов подбора: {updated}.");
        }

        if (skipped.Count > 0)
        {
            ShowInfo(
                InfoBarSeverity.Warning,
                "Некоторые элементы пропущены",
                "Для этих папок и ярлыков иконку изменить нельзя:",
                string.Join("\n", skipped.Take(6)) + (skipped.Count > 6 ? $"\n…и ещё {skipped.Count - 6}" : string.Empty));
        }
        else if (updated > 0)
        {
            ShowInfo(
                InfoBarSeverity.Informational,
                "Список подбора обновлён",
                $"Уже добавленных элементов обновлено: {updated}. Их состояние перечитано с диска — можно выбрать другую иконку и применить её снова.");
        }

        if (added > 0)
        {
            _services.Logger.Info($"В список подбора добавлено элементов: {added}.");
        }
    }

    /// <summary>
    /// Подбор иконки для ярлыка: если ярлык ведёт на EXE — берём иконку из него;
    /// если на папку — учитываем её содержимое и название ярлыка; иначе подбираем по названию.
    /// </summary>
    private async Task<SuggestionResult> SuggestForShortcutAsync(string shortcutName, string? targetPath)
    {
        if (!string.IsNullOrWhiteSpace(targetPath) &&
            string.Equals(Path.GetExtension(targetPath), ".exe", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(targetPath))
        {
            return new SuggestionResult
            {
                Kind = SuggestionKind.Executable,
                ExecutablePath = targetPath,
                ExecutableIconIndex = 0,
                Reason = $"иконка из файла {Path.GetFileName(targetPath)} (ярлык)",
            };
        }

        var engine = _services.Engine;
        return await Task.Run(() =>
        {
            FolderSignals? signals = null;
            if (!string.IsNullOrWhiteSpace(targetPath) && Directory.Exists(targetPath))
            {
                signals = FolderSignalScanner.Scan(targetPath, ShortcutService.TryResolveTarget);
            }

            return engine.SuggestForName(shortcutName, signals);
        });
    }

    /// <summary>Подтверждает все папки и ярлыки, для которых есть предложенная или выбранная иконка.</summary>
    public void ConfirmAllSuggested()
    {
        var changed = 0;
        foreach (var row in Rows.ToList())
        {
            if (row.SuggestedIcon is not null && !row.IsSkipped && !row.IsConfirmed)
            {
                row.IsConfirmed = true;
                changed++;
            }
        }

        UpdateState();

        if (changed == 0)
        {
            ShowInfo(InfoBarSeverity.Informational, "Нет элементов для подтверждения", "Все элементы с предложенной иконкой уже подтверждены или пропущены.");
        }
        else
        {
            ShowInfo(InfoBarSeverity.Success, "Предложенные иконки подтверждены", $"Подтверждено элементов: {changed}. Проверьте список и нажмите «Применить подтверждённые».");
        }
    }

    public void ClearAll()
    {
        if (IsApplying)
        {
            return;
        }

        Rows.Clear();
        _pendingGroup.Clear();
        _appliedGroup.Clear();
        SyncGroupsPresence();
        CloseInfo();
        UpdateState();
    }

    public void RemoveRow(FolderSuggestionRow row)
    {
        if (IsApplying)
        {
            return;
        }

        if (!Rows.Remove(row))
        {
            return;
        }

        _pendingGroup.Remove(row);
        _appliedGroup.Remove(row);
        SyncGroupsPresence();
        UpdateState();
    }

    /// <summary>Применяет иконки ко всем подтверждённым папкам и ярлыкам (кроме уже применённых).</summary>
    public async Task ApplyConfirmedAsync()
    {
        if (IsApplying)
        {
            return;
        }

        var targets = Rows.Where(r => r.IsConfirmed && !r.IsApplied && r.SuggestedIcon is not null).ToList();
        if (targets.Count == 0)
        {
            ShowInfo(InfoBarSeverity.Informational, "Нет подтверждённых элементов", "Подтвердите хотя бы одну папку или ярлык с предложенной иконкой или выберите иконку вручную.");
            return;
        }

        CloseInfo();
        IsApplying = true;
        ApplyMaximum = targets.Count;
        ApplyProgress = 0;
        ApplyStatusText = $"Применение… 0 из {targets.Count}";
        UpdateState();

        var ok = 0;
        var errors = new List<string>();
        var warnings = new List<string>();
        var index = 0;
        var preparedAny = false;
        var portableShortcutWarningAdded = false;

        foreach (var row in targets)
        {
            index++;
            ApplyStatusText = $"Применение: {row.FolderName} ({index} из {targets.Count})";
            var icon = row.SuggestedIcon!;

            try
            {
                var guard = row.IsShortcut
                    ? FolderGuard.CheckShortcut(row.FolderPath)
                    : _services.FolderIcons.CheckFolder(row.FolderPath);
                if (!guard.CanModify)
                {
                    errors.Add($"{row.FolderName}: {guard.BlockReason}");
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(guard.Warning))
                    {
                        warnings.Add($"{row.FolderName}: {guard.Warning}");
                    }

                    var isPortable = PortableIcons.IsRemovablePath(row.FolderPath);

                    // Ярлык на съёмном носителе, ведущий на EXE: стандартная иконка ярлыка уже берётся
                    // из цели, поэтому не записываем абсолютный путь — так иконка переживёт смену буквы диска.
                    if (row.IsShortcut && isPortable && IsDefaultTargetIconSuggestion(row))
                    {
                        await Task.Run(() => ShortcutService.RemoveIcon(row.FolderPath, throwOnGuardError: true));
                        row.MarkDefaultApplied(row.TargetPath);
                        ok++;
                    }
                    else
                    {
                        PreparedIcon prepared;
                        if (row.LibraryEntry is not null && !string.IsNullOrEmpty(row.LibraryIcoPath) && File.Exists(row.LibraryIcoPath))
                        {
                            prepared = new PreparedIcon(row.LibraryEntry, row.LibraryIcoPath, _services.Library.ResolveSvgPath(row.LibraryEntry), icon, row.Style, row.ColorHex);
                        }
                        else
                        {
                            prepared = await _services.Catalog.PrepareLibraryIconAsync(icon, row.Style, row.ColorHex);
                            row.LibraryEntry = prepared.Entry;
                            row.LibraryIcoPath = prepared.IcoPath;
                            preparedAny = true;
                        }

                        var icoPath = prepared.IcoPath;
                        if (row.IsShortcut)
                        {
                            await Task.Run(() => ShortcutService.SetIcon(row.FolderPath, icoPath, 0, isPortable));
                            if (isPortable)
                            {
                                var portablePath = PortableIcons.GetShortcutIconPath(row.FolderPath);
                                row.MarkApplied(portablePath, "Текущая: " + Path.GetFileName(portablePath), portablePath);
                                if (!portableShortcutWarningAdded)
                                {
                                    warnings.Add("Ярлыки на съёмном диске: иконка сохранена рядом с ярлыком, но Windows хранит путь к иконке ярлыка абсолютным — при смене буквы диска на другом ПК значок ярлыка может не отобразиться. Иконки папок переносятся всегда.");
                                    portableShortcutWarningAdded = true;
                                }
                            }
                            else
                            {
                                row.MarkApplied(icoPath);
                            }
                        }
                        else
                        {
                            await Task.Run(() => _services.FolderIcons.ApplyIcon(row.FolderPath, icoPath, 0, isPortable));
                            if (isPortable)
                            {
                                row.MarkApplied(icoPath, "Текущая: портативная", ".iconmanager.ico — хранится в папке и переносится вместе с ней");
                            }
                            else
                            {
                                row.MarkApplied(icoPath);
                            }
                        }

                        ok++;
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{row.FolderName}: {ex.Message}");
                _services.Logger.Warn($"Не удалось применить иконку к «{row.FolderPath}»: {ex.Message}");
            }

            ApplyProgress = index;
            ApplyStatusText = $"Применение… {index} из {targets.Count}";
        }

        IsApplying = false;
        ApplyStatusText = string.Empty;
        if (preparedAny)
        {
            _services.Catalog.ReloadLibrary();
        }

        UpdateState();

        var summary = $"применено {ok} из {targets.Count}";
        var details = string.Empty;
        if (errors.Count > 0)
        {
            details += "Ошибки:\n" + string.Join("\n", errors.Take(8)) + (errors.Count > 8 ? $"\n…и ещё {errors.Count - 8}" : string.Empty);
        }

        if (warnings.Count > 0)
        {
            details += (details.Length > 0 ? "\n\n" : string.Empty) + "Предупреждения:\n" + string.Join("\n", warnings.Take(6)) + (warnings.Count > 6 ? $"\n…и ещё {warnings.Count - 6}" : string.Empty);
        }

        if (errors.Count == 0 && warnings.Count == 0)
        {
            ShowInfo(InfoBarSeverity.Success, $"Готово: {summary}", "Иконки применены. Если Проводник не обновил значки сразу, нажмите F5.");
        }
        else if (errors.Count == 0)
        {
            ShowInfo(InfoBarSeverity.Success, $"Готово: {summary}", "Иконки применены, есть предупреждения:", details);
        }
        else
        {
            ShowInfo(ok > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Error, $"Применение завершено: {summary}", "Не все элементы удалось обновить:", details);
        }
    }

    private static bool IsDefaultTargetIconSuggestion(FolderSuggestionRow row)
    {
        if (!row.IsShortcut || string.IsNullOrWhiteSpace(row.TargetPath))
        {
            return false;
        }

        var icon = row.SuggestedIcon;
        if (icon is null ||
            !string.Equals(icon.Source, IconSources.Executable, StringComparison.OrdinalIgnoreCase) ||
            icon.IconIndex != 0 ||
            string.IsNullOrWhiteSpace(icon.FilePath))
        {
            return false;
        }

        if (!string.Equals(Path.GetExtension(row.TargetPath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            return string.Equals(
                Path.GetFullPath(icon.FilePath),
                Path.GetFullPath(row.TargetPath),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Возвращает папке или ярлыку стандартную иконку.</summary>
    public async Task RemoveIconAsync(FolderSuggestionRow row)
    {
        try
        {
            if (row.IsShortcut)
            {
                var removed = await Task.Run(() => ShortcutService.RemoveIcon(row.FolderPath, throwOnGuardError: true));
                row.MarkStandard();
                if (removed.HadCustomIcon)
                {
                    ShowInfo(InfoBarSeverity.Success, $"Стандартная иконка возвращена: «{row.FolderName}»", "Пользовательская иконка ярлыка удалена. Если Проводник не обновил значок сразу, нажмите F5.");
                }
                else
                {
                    ShowInfo(InfoBarSeverity.Informational, $"У ярлыка «{row.FolderName}» не было пользовательской иконки", "Изменять нечего.");
                }

                return;
            }

            var result = await Task.Run(() => _services.FolderIcons.RemoveIcon(row.FolderPath, throwOnGuardError: true));
            if (result.HadIcon)
            {
                row.MarkStandard();
                var suffix = result.IniDeleted ? ", desktop.ini удалён" : string.Empty;
                ShowInfo(InfoBarSeverity.Success, $"Стандартная иконка возвращена: «{row.FolderName}»", $"Пользовательская иконка удалена{suffix}. Если Проводник не обновил значок сразу, нажмите F5.");
            }
            else
            {
                row.MarkStandard();
                ShowInfo(InfoBarSeverity.Informational, $"У папки «{row.FolderName}» не было пользовательской иконки", "Изменять нечего.");
            }
        }
        catch (Exception ex)
        {
            ShowInfo(InfoBarSeverity.Error, "Не удалось вернуть стандартную иконку", $"{row.FolderName}: {ex.Message}");
        }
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

    /// <summary>Вызывается строкой при изменении подтверждения/пропуска/применения.</summary>
    public void OnRowStateChanged(FolderSuggestionRow row)
    {
        UpdateFilterMembership(row);
        UpdateState();
    }

    public void UpdateState()
    {
        var confirmed = Rows.Count(r => r.IsConfirmed);
        var skipped = Rows.Count(r => r.IsSkipped);
        var applied = Rows.Count(r => r.IsApplied);
        var pendingApply = Rows.Count(r => r.IsConfirmed && !r.IsApplied && r.SuggestedIcon is not null);
        var filteredCount = _pendingGroup.Count + _appliedGroup.Count;

        CounterText = Rows.Count == 0
            ? string.Empty
            : $"Показано: {filteredCount} из {Rows.Count} · подтверждено: {confirmed} · обработано: {applied} · пропущено: {skipped}";
        ApplyButtonText = $"Применить подтверждённые ({pendingApply})";
        CanApply = !IsApplying && pendingApply > 0;
        EmptyVisibility = Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ListVisibility = Rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ToolbarVisibility = Rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ProgressVisibility = IsApplying ? Visibility.Visible : Visibility.Collapsed;
        IdleVisibility = IsApplying ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool MatchesFilter(FolderSuggestionRow row) => SelectedFilterIndex switch
    {
        1 => !row.IsConfirmed && !row.IsSkipped,
        2 => row.IsConfirmed,
        3 => row.IsSkipped,
        _ => true,
    };

    private void UpdateFilterMembership(FolderSuggestionRow row)
    {
        var shouldShow = MatchesFilter(row);
        var target = row.IsApplied ? _appliedGroup : _pendingGroup;
        var other = row.IsApplied ? _pendingGroup : _appliedGroup;

        other.Remove(row);
        if (shouldShow)
        {
            if (!target.Contains(row))
            {
                InsertOrdered(target, row);
            }
        }
        else
        {
            target.Remove(row);
        }

        SyncGroupsPresence();
    }

    private void RebuildFilter()
    {
        _pendingGroup.Clear();
        _appliedGroup.Clear();
        foreach (var row in Rows)
        {
            if (MatchesFilter(row))
            {
                (row.IsApplied ? _appliedGroup : _pendingGroup).Add(row);
            }
        }

        SyncGroupsPresence();
        UpdateState();
    }

    private void AddRowToGroup(FolderSuggestionRow row)
    {
        if (!MatchesFilter(row))
        {
            return;
        }

        var target = row.IsApplied ? _appliedGroup : _pendingGroup;
        if (!target.Contains(row))
        {
            target.Add(row);
        }

        SyncGroupsPresence();
    }

    private void InsertOrdered(SuggestionRowGroup group, FolderSuggestionRow row)
    {
        var rowIndex = Rows.IndexOf(row);
        if (rowIndex < 0)
        {
            rowIndex = int.MaxValue;
        }

        var insertAt = group.Count;
        for (var i = 0; i < group.Count; i++)
        {
            if (Rows.IndexOf(group[i]) > rowIndex)
            {
                insertAt = i;
                break;
            }
        }

        if (insertAt >= group.Count)
        {
            group.Add(row);
        }
        else
        {
            group.Insert(insertAt, row);
        }
    }

    private void SyncGroupsPresence()
    {
        if (_pendingGroup.Count == 0)
        {
            Groups.Remove(_pendingGroup);
        }
        else if (!Groups.Contains(_pendingGroup))
        {
            Groups.Insert(0, _pendingGroup);
        }

        if (_appliedGroup.Count == 0)
        {
            Groups.Remove(_appliedGroup);
        }
        else if (!Groups.Contains(_appliedGroup))
        {
            Groups.Add(_appliedGroup);
        }
    }

    private (string Text, string Tip) GetCurrentIconInfo(string path, bool isShortcut)
    {
        if (isShortcut)
        {
            if (ShortcutService.TryGetCurrentIcon(path, out var shortcutIconPath, out var shortcutIconIndex) &&
                !string.IsNullOrWhiteSpace(shortcutIconPath))
            {
                return ("Текущая: " + Path.GetFileName(shortcutIconPath), $"{shortcutIconPath},{shortcutIconIndex}");
            }

            return ("Текущая: стандартная", "Пользовательская иконка не задана");
        }

        if (_services.FolderIcons.TryGetCurrentIcon(path, out var resource) && !string.IsNullOrWhiteSpace(resource.Path))
        {
            if (!Path.IsPathRooted(resource.Path))
            {
                return ("Текущая: портативная", $"{resource.Path} — хранится в папке и переносится вместе с ней");
            }

            return ("Текущая: " + Path.GetFileName(resource.Path), resource.Path);
        }

        return ("Текущая: стандартная", "Пользовательская иконка не задана");
    }
}
