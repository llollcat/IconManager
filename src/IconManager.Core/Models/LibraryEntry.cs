using System.Text.Json.Serialization;

namespace IconManager.Core.Models;

/// <summary>
/// Запись library.json — список файлов библиотеки иконок.
/// Не хранит информацию о папках: единственный источник правды о применённой иконке — desktop.ini.
/// </summary>
public sealed class LibraryEntry
{
    public string Slug { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    /// <summary>Источник: "si", "lu" — каталог; "file" — свой файл; "exe" — иконка из EXE/DLL.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Использованный цвет в формате RRGGBB (для плитки — цвет подложки). Для своих иконок пусто.</summary>
    public string Color { get; set; } = string.Empty;

    /// <summary>"glyph", "tile" или "native" (своя иконка в исходном виде).</summary>
    public string Style { get; set; } = IconStyleExtensions.TileKey;

    /// <summary>Относительный путь к .ico внутри папки библиотеки (например, "icons/si-github-tile.ico").</summary>
    public string IcoFile { get; set; } = string.Empty;

    /// <summary>Относительный путь к оригинальному .svg внутри папки библиотеки (например, "svg/si-github.svg"). Пусто, если SVG нет.</summary>
    public string SvgFile { get; set; } = string.Empty;

    /// <summary>Откуда взята своя иконка (путь к исходному файлу) — только для справки.</summary>
    public string? Origin { get; set; }

    [JsonIgnore]
    public IconStyle StyleValue => IconStyleExtensions.Parse(Style);

    /// <summary>Пользовательская иконка (свой файл или из EXE), а не вариант из каталога.</summary>
    [JsonIgnore]
    public bool IsCustom => IconSources.IsCustom(Source);

    [JsonIgnore]
    public string VariantKey => $"{Source}:{Slug}:{Style}:{Color}";
}
