using IconManager.Core.Models;

namespace IconManager.App.Models;

/// <summary>Выбранная пользователем иконка со стилем и цветом.</summary>
public sealed record IconChoice(CatalogIcon Icon, IconStyle Style, string ColorHex)
{
    public string NormalizedColorHex => IconManager.Core.Services.ColorHex.Normalize(ColorHex);
}
