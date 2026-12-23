using CommunityToolkit.Mvvm.ComponentModel;
using IconManager.App.Services;
using IconManager.Core.Models;
using IconManager.Core.Services;
using Microsoft.UI.Xaml.Media.Imaging;

namespace IconManager.App.Models;

/// <summary>Плитка иконки в единой сетке каталога (иконка + асинхронно загружаемый предпросмотр).</summary>
public sealed partial class IconTile : ObservableObject
{
    public CatalogIcon Icon { get; }

    /// <summary>Цвет предпросмотра плитки (с учётом настроек цвета по умолчанию).</summary>
    public string PreviewColorHex { get; }

    public string Title => Icon.Title;

    public string ToolTipText => $"{Icon.Title}\n{Icon.SourceDisplayName}: {Icon.Slug}";

    [ObservableProperty]
    private BitmapImage? _preview;

    [ObservableProperty]
    private bool _isFavorite;

    public bool IsNative => CatalogService.IsNativeIcon(Icon);

    public IconTile(CatalogIcon icon, bool isFavorite = false, string? previewColorHex = null)
    {
        Icon = icon;
        _isFavorite = isFavorite;
        PreviewColorHex = ColorHex.Normalize(previewColorHex ?? icon.Hex);
    }
}

/// <summary>Подготовленная иконка библиотеки: .ico для применения и (для каталога) исходный SVG.</summary>
public sealed record PreparedIcon(LibraryEntry? Entry, string IcoPath, string? SvgPath, CatalogIcon Icon, IconStyle Style, string ColorHex)
{
    /// <summary>Отображаемое название (из library.json или из иконки каталога).</summary>
    public string Title => Entry?.Title ?? Icon.Title;

    /// <summary>Относительный путь в library.json либо имя файла для иконок вне индекса.</summary>
    public string DisplayPath => Entry?.IcoFile ?? Path.GetFileName(IcoPath);
}
