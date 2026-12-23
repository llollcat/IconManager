using IconManager.Core.Services;

namespace IconManager.Core.Models;

/// <summary>
/// Настройки приложения (%LOCALAPPDATA%\Icon Manager\settings.json).
/// </summary>
public sealed class AppSettings
{
    /// <summary>Путь к библиотеке иконок. По умолчанию — «Документы\Icon Manager».</summary>
    public string LibraryPath { get; set; } = string.Empty;

    /// <summary>Стиль иконок по умолчанию для подбора и новых сохранений.</summary>
    public IconStyle DefaultStyle { get; set; } = IconStyle.Tile;

    /// <summary>Режим выбора цвета для новых иконок: фирменный, выбранный или случайный.</summary>
    public DefaultColorMode DefaultColorMode { get; set; } = DefaultColorMode.Brand;

    /// <summary>Выбранный цвет (RRGGBB) для режима <see cref="DefaultColorMode.Selected"/>.</summary>
    public string DefaultColorHex { get; set; } = ColorHex.Default;

    /// <summary>Показывать пункт «Изменить иконки…» в контекстном меню папок.</summary>
    public bool ContextMenuEnabled { get; set; } = true;

    /// <summary>Когда последний раз синхронизировался индекс Simple Icons.</summary>
    public DateTimeOffset? SimpleIconsIndexSyncedAt { get; set; }

    /// <summary>
    /// Избранные иконки: ключи каталога (например, "si:github", "lu:music") или
    /// файлов библиотеки ("lib:icons/si-github-tile.ico"). Показываются вверху списка.
    /// </summary>
    public List<string> Favorites { get; set; } = new();
}
