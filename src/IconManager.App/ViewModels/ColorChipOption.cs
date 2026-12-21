using CommunityToolkit.Mvvm.ComponentModel;
using IconManager.App.Services;
using Microsoft.UI.Xaml.Media;

namespace IconManager.App.ViewModels;

/// <summary>Цветовой чип в панели выбора цвета иконки.</summary>
public sealed partial class ColorChipOption : ObservableObject
{
    private static readonly SolidColorBrush TransparentBrush = new(global::Windows.UI.Color.FromArgb(0, 0, 0, 0));
    private static readonly SolidColorBrush SelectedRingBrush = new(global::Windows.UI.Color.FromArgb(255, 0, 120, 212));

    public string Hex { get; }

    public string HexLabel => "#" + Hex;

    public SolidColorBrush Fill { get; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private SolidColorBrush _selectionBrush = TransparentBrush;

    [ObservableProperty]
    private double _selectionThickness = 2;

    public ColorChipOption(string hex)
    {
        Hex = IconManager.Core.Services.ColorHex.Normalize(hex);
        Fill = BitmapHelper.ToBrush(Hex);
    }

    partial void OnIsSelectedChanged(bool value)
    {
        SelectionBrush = value ? SelectedRingBrush : TransparentBrush;
        SelectionThickness = value ? 2.5 : 2;
    }
}
