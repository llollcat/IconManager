using IconManager.Core.Models;

namespace IconManager.Core.Services;

/// <summary>
/// Единое определение внешнего вида новых иконок по настройкам:
/// стиль (плитка/глиф) и цвет (фирменный, выбранный или случайный).
/// </summary>
public static class DefaultAppearance
{
    public static IconStyle ResolveStyle(AppSettings settings) =>
        Enum.IsDefined(settings.DefaultStyle) ? settings.DefaultStyle : IconStyle.Tile;

    public static DefaultColorMode ResolveColorMode(AppSettings settings) =>
        Enum.IsDefined(settings.DefaultColorMode) ? settings.DefaultColorMode : DefaultColorMode.Brand;

    /// <summary>
    /// Вычисляет цвет для новой иконки с учётом режима из настроек.
    /// <paramref name="brandHex"/> используется только в режиме <see cref="DefaultColorMode.Brand"/>.
    /// </summary>
    public static string ResolveColor(AppSettings settings, string? brandHex, Random? random = null)
    {
        return ResolveColorMode(settings) switch
        {
            DefaultColorMode.Selected => ColorHex.Normalize(settings.DefaultColorHex),
            DefaultColorMode.Random => RandomColor(random),
            _ => ColorHex.Normalize(brandHex),
        };
    }

    /// <summary>Возвращает случайный цвет из палитры приложения.</summary>
    public static string RandomColor(Random? random = null)
    {
        var generator = random ?? Random.Shared;
        var index = generator.Next(ColorHex.Palette.Count);
        return ColorHex.Normalize(ColorHex.Palette[index]);
    }
}
