using System.Collections.ObjectModel;
using IconManager.App.ViewModels;
using IconManager.Core.Models;
using IconManager.Core.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IconManager.App.Controls;

/// <summary>Панель выбора стиля (плитка/глиф) и цвета иконки.</summary>
public sealed partial class IconCustomizer : UserControl
{
    private bool _suppress;

    public ObservableCollection<ColorChipOption> Chips { get; } = new();

    public IconStyle SelectedStyle { get; private set; } = IconStyle.Tile;

    public string SelectedColorHex { get; private set; } = ColorHex.Default;

    /// <summary>Событие возникает при изменении стиля или цвета пользователем (и при программной установке).</summary>
    public event EventHandler? SelectionChanged;

    public IconCustomizer()
    {
        InitializeComponent();
        var groupName = "IconStyle_" + Guid.NewGuid().ToString("N");
        TileRadio.GroupName = groupName;
        GlyphRadio.GroupName = groupName;
        ChipsRepeater.ItemsSource = Chips;
    }

    /// <summary>Устанавливает текущие стиль/цвет и список доступных цветов (палитра + фирменный + текущий).</summary>
    public void Configure(IconStyle style, string colorHex, string? brandHex)
    {
        _suppress = true;
        try
        {
            SelectedStyle = style;
            SelectedColorHex = ColorHex.Normalize(colorHex);

            TileRadio.IsChecked = style == IconStyle.Tile;
            GlyphRadio.IsChecked = style == IconStyle.Glyph;

            RebuildChips(brandHex);
        }
        finally
        {
            _suppress = false;
        }

        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Добавляет фирменный цвет иконки в список чипов (не меняя выбранный цвет).</summary>
    public void SetBrandHex(string? brandHex)
    {
        if (string.IsNullOrWhiteSpace(brandHex))
        {
            return;
        }

        var brand = ColorHex.Normalize(brandHex);
        if (Chips.Any(c => string.Equals(c.Hex, brand, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        // Фирменный цвет показываем первым, чтобы он был заметен.
        Chips.Insert(0, new ColorChipOption(brand) { IsSelected = false });
    }

    private void RebuildChips(string? brandHex)
    {
        Chips.Clear();

        void Add(string hex)
        {
            var normalized = ColorHex.Normalize(hex);
            if (Chips.Any(c => string.Equals(c.Hex, normalized, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            Chips.Add(new ColorChipOption(normalized) { IsSelected = string.Equals(normalized, SelectedColorHex, StringComparison.OrdinalIgnoreCase) });
        }

        if (!string.IsNullOrWhiteSpace(brandHex))
        {
            Add(brandHex);
        }

        Add(SelectedColorHex);

        foreach (var hex in ColorHex.Palette)
        {
            Add(hex);
        }

        // Выбранный цвет может отсутствовать в палитре и не совпадать с фирменным — тогда чип не отмечен,
        // но SelectedColorHex остаётся корректным.
        if (!Chips.Any(c => c.IsSelected))
        {
            Add(SelectedColorHex);
            Chips[^1].IsSelected = true;
        }
    }

    private void OnStyleChecked(object sender, RoutedEventArgs e)
    {
        if (_suppress)
        {
            return;
        }

        var style = ReferenceEquals(sender, GlyphRadio) ? IconStyle.Glyph : IconStyle.Tile;
        if (style == SelectedStyle)
        {
            return;
        }

        SelectedStyle = style;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not ColorChipOption chip)
        {
            return;
        }

        if (string.Equals(chip.Hex, SelectedColorHex, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _suppress = true;
        try
        {
            SelectedColorHex = chip.Hex;
            foreach (var option in Chips)
            {
                option.IsSelected = string.Equals(option.Hex, SelectedColorHex, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            _suppress = false;
        }

        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
