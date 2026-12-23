using CommunityToolkit.Mvvm.ComponentModel;
using IconManager.App.Models;
using IconManager.Core.Models;
using IconManager.Core.Services;
using IconManager.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace IconManager.App.ViewModels;

/// <summary>Строка массового подбора: папка или ярлык, текущая иконка, предложение и действия пользователя.</summary>
public sealed partial class FolderSuggestionRow : ObservableObject
{
    private readonly SuggestionViewModel? _owner;
    private bool _suppressOwner;

    public string FolderPath { get; }

    public string FolderName { get; }

    /// <summary>Элемент — ярлык Windows (.lnk), а не папка.</summary>
    public bool IsShortcut { get; }

    /// <summary>Цель ярлыка (для папок — null).</summary>
    public string? TargetPath { get; }

    [ObservableProperty]
    private string _warningText = string.Empty;

    public Visibility WarningVisibility => string.IsNullOrEmpty(WarningText) ? Visibility.Collapsed : Visibility.Visible;

    [ObservableProperty]
    private CatalogIcon? _suggestedIcon;

    [ObservableProperty]
    private string _reasonText = string.Empty;

    [ObservableProperty]
    private IconStyle _style;

    [ObservableProperty]
    private string _colorHex = IconManager.Core.Services.ColorHex.Default;

    [ObservableProperty]
    private LibraryEntry? _libraryEntry;

    [ObservableProperty]
    private string? _libraryIcoPath;

    [ObservableProperty]
    private BitmapImage? _previewImage;

    [ObservableProperty]
    private bool _isConfirmed;

    [ObservableProperty]
    private bool _isSkipped;

    [ObservableProperty]
    private bool _isApplied;

    [ObservableProperty]
    private string _currentIconText = "Текущая: стандартная";

    [ObservableProperty]
    private string _currentIconToolTip = "Пользовательская иконка не задана";

    [ObservableProperty]
    private string _proposalTitle = "Не подобрано";

    [ObservableProperty]
    private string _statusText = "Подтверждено";

    [ObservableProperty]
    private string _confirmLabel = "Подтверждено";

    [ObservableProperty]
    private string _skipLabel = "Пропустить";

    [ObservableProperty]
    private SolidColorBrush _statusBrush = RowBrushes.Green;

    /// <summary>Подтвердить можно только строку, для которой есть предложенная или выбранная иконка.</summary>
    public bool CanConfirm => SuggestedIcon is not null;

    public FolderSuggestionRow(
        SuggestionViewModel owner,
        string folderPath,
        FolderGuardResult guard,
        SuggestionResult suggestion,
        IconStyle style,
        string colorHex,
        BitmapImage? preview,
        string currentIconText,
        string currentIconToolTip,
        bool isShortcut = false,
        string? targetPath = null)
    {
        _owner = owner;
        _suppressOwner = true;

        FolderPath = folderPath;
        IsShortcut = isShortcut;
        TargetPath = targetPath;
        FolderName = isShortcut
            ? Path.GetFileNameWithoutExtension(folderPath)
            : SuggestionEngine.GetFolderDisplayName(folderPath);
        _warningText = guard.Warning ?? string.Empty;
        _suggestedIcon = suggestion.Icon;
        _reasonText = suggestion.Reason;
        _style = style;
        _colorHex = IconManager.Core.Services.ColorHex.Normalize(colorHex);
        _previewImage = preview;
        _currentIconText = currentIconText;
        _currentIconToolTip = currentIconToolTip;
        // Правило простое: всё, для чего нашлась иконка (EXE внутри папки или совпадение по имени), готово к применению.
        _isConfirmed = suggestion.HasIcon;

        RefreshDerived();
        _suppressOwner = false;
    }

    public void ToggleConfirmed() => IsConfirmed = !IsConfirmed;

    public void ToggleSkipped() => IsSkipped = !IsSkipped;

    partial void OnIsConfirmedChanged(bool value)
    {
        if (value && _isSkipped)
        {
            IsSkipped = false;
        }

        if (!value)
        {
            IsApplied = false;
        }

        RefreshDerived();
        if (!_suppressOwner)
        {
            _owner?.OnRowStateChanged(this);
        }
    }

    partial void OnIsSkippedChanged(bool value)
    {
        if (value && _isConfirmed)
        {
            IsConfirmed = false;
        }

        RefreshDerived();
        if (!_suppressOwner)
        {
            _owner?.OnRowStateChanged(this);
        }
    }

    partial void OnIsAppliedChanged(bool value)
    {
        RefreshDerived();
        if (!_suppressOwner)
        {
            _owner?.OnRowStateChanged(this);
        }
    }

    partial void OnSuggestedIconChanged(CatalogIcon? value)
    {
        OnPropertyChanged(nameof(CanConfirm));
        RefreshDerived();
    }

    partial void OnWarningTextChanged(string value) => OnPropertyChanged(nameof(WarningVisibility));

    /// <summary>Пользователь вручную выбрал иконку в диалоге поиска.</summary>
    public void SetCustomChoice(CatalogIcon icon, IconStyle style, string colorHex, PreparedIcon prepared, BitmapImage? preview)
    {
        _suppressOwner = true;

        SuggestedIcon = icon;
        ReasonText = "выбрано вручную";
        Style = style;
        ColorHex = IconManager.Core.Services.ColorHex.Normalize(colorHex);
        LibraryEntry = prepared.Entry;
        LibraryIcoPath = prepared.IcoPath;
        PreviewImage = preview;

        IsSkipped = false;
        IsApplied = false;
        IsConfirmed = true;

        _suppressOwner = false;
        RefreshDerived();
        _owner?.OnRowStateChanged(this);
    }

    /// <summary>Иконка успешно записана в desktop.ini папки или в ярлык.</summary>
    public void MarkApplied(string icoPath, string? currentIconText = null, string? currentIconToolTip = null)
    {
        _suppressOwner = true;
        LibraryIcoPath = icoPath;
        CurrentIconText = currentIconText ?? "Текущая: " + Path.GetFileName(icoPath);
        CurrentIconToolTip = currentIconToolTip ?? icoPath;
        IsApplied = true;
        _suppressOwner = false;
        RefreshDerived();
        _owner?.OnRowStateChanged(this);
    }

    /// <summary>
    /// Иконка применена без записи собственной: ярлык на съёмном носителе показывает стандартную
    /// иконку своей EXE-цели (она переносится вместе с носителем).
    /// </summary>
    public void MarkDefaultApplied(string? targetPath = null)
    {
        _suppressOwner = true;
        LibraryEntry = null;
        LibraryIcoPath = null;
        CurrentIconText = "Текущая: стандартная (иконка программы)";
        CurrentIconToolTip = targetPath ?? "Пользовательская иконка не задана";
        IsApplied = true;
        _suppressOwner = false;
        RefreshDerived();
        _owner?.OnRowStateChanged(this);
    }

    /// <summary>Пользовательская иконка удалена — папка снова со стандартной иконкой.</summary>
    public void MarkStandard()
    {
        _suppressOwner = true;
        LibraryEntry = null;
        LibraryIcoPath = null;
        CurrentIconText = "Текущая: стандартная";
        CurrentIconToolTip = "Пользовательская иконка не задана";
        IsApplied = false;
        IsConfirmed = false;
        _suppressOwner = false;
        RefreshDerived();
        _owner?.OnRowStateChanged(this);
    }

    /// <summary>
    /// Повторное добавление уже присутствующего элемента: перечитываем текущую иконку с диска
    /// и возвращаем строку в работу, чтобы можно было снова изменить и применить иконку.
    /// </summary>
    public void RefreshFromDisk(string currentIconText, string currentIconToolTip, string? warningText)
    {
        _suppressOwner = true;
        CurrentIconText = currentIconText;
        CurrentIconToolTip = currentIconToolTip;
        WarningText = warningText ?? string.Empty;
        if (IsApplied)
        {
            IsApplied = false;
        }

        _suppressOwner = false;
        RefreshDerived();
        _owner?.OnRowStateChanged(this);
    }

    private void RefreshDerived()
    {
        ProposalTitle = SuggestedIcon?.Title ?? "Не подобрано";
        ConfirmLabel = IsConfirmed ? "Подтверждено" : "Подтвердить";
        SkipLabel = IsSkipped ? "Пропущено" : "Пропустить";

        if (SuggestedIcon is null)
        {
            StatusText = IsSkipped ? "Пропущено" : "Нужно выбрать иконку";
            StatusBrush = RowBrushes.Gray;
        }
        else if (IsSkipped)
        {
            StatusText = "Пропущено";
            StatusBrush = RowBrushes.Gray;
        }
        else if (IsApplied)
        {
            StatusText = "Применено";
            StatusBrush = RowBrushes.Blue;
        }
        else if (IsConfirmed)
        {
            StatusText = "Подтверждено";
            StatusBrush = RowBrushes.Green;
        }
        else
        {
            StatusText = "К подтверждению";
            StatusBrush = RowBrushes.Amber;
        }
    }
}

/// <summary>Кисти для бейджей строк (цвета читаемы и в светлой, и в тёмной теме).</summary>
internal static class RowBrushes
{
    public static readonly SolidColorBrush Green = Create(22, 163, 74);
    public static readonly SolidColorBrush Amber = Create(217, 119, 6);
    public static readonly SolidColorBrush Gray = Create(100, 116, 139);
    public static readonly SolidColorBrush Blue = Create(37, 99, 235);

    private static SolidColorBrush Create(byte r, byte g, byte b) => new(global::Windows.UI.Color.FromArgb(255, r, g, b));
}
