namespace IconManager.Core.Models;

/// <summary>Вариант отрисовки монохромной иконки.</summary>
public enum IconStyle
{
    /// <summary>Глиф фирменного/выбранного цвета на прозрачном фоне.</summary>
    Glyph = 0,

    /// <summary>Белый глиф на цветной скруглённой подложке.</summary>
    Tile = 1,
}

public static class IconStyleExtensions
{
    public const string GlyphKey = "glyph";
    public const string TileKey = "tile";

    public static string ToKey(this IconStyle style) => style == IconStyle.Tile ? TileKey : GlyphKey;

    public static IconStyle Parse(string? value) =>
        string.Equals(value, TileKey, StringComparison.OrdinalIgnoreCase) ? IconStyle.Tile : IconStyle.Glyph;

    public static string GetDisplayName(this IconStyle style) =>
        style == IconStyle.Tile ? "Плитка (белый глиф на подложке)" : "Глиф в цвете";

    public static string GetShortDescription(this IconStyle style, string colorHex) =>
        style == IconStyle.Tile ? $"Плитка · #{colorHex}" : $"Глиф · #{colorHex}";
}
