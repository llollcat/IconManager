using System.Text.Json.Serialization;

namespace IconManager.Core.Models;

/// <summary>
/// Источники иконок. Короткие префиксы используются в именах файлов библиотеки.
/// </summary>
public static class IconSources
{
    /// <summary>Simple Icons (бренды).</summary>
    public const string SimpleIcons = "si";

    /// <summary>Встроенный набор общих иконок (Lucide).</summary>
    public const string Bundled = "lu";

    /// <summary>Своя иконка, импортированная из файла (SVG, PNG, ICO и т.п.).</summary>
    public const string OwnFile = "file";

    /// <summary>Иконка, извлечённая из исполняемого файла или библиотеки (EXE/DLL).</summary>
    public const string Executable = "exe";

    /// <summary>Файл .ico, найденный в папке библиотеки (например, в пользовательской папке).</summary>
    public const string LibraryFile = "lib";

    /// <summary>Пользовательская иконка (свой файл или иконка из EXE).</summary>
    public static bool IsCustom(string? source) =>
        string.Equals(source, OwnFile, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(source, Executable, StringComparison.OrdinalIgnoreCase);

    public static string GetDisplayName(string? source) => source?.ToLowerInvariant() switch
    {
        SimpleIcons => "Simple Icons",
        Bundled => "Встроенный набор",
        OwnFile => "Своя иконка",
        Executable => "Иконка из EXE",
        LibraryFile => "Файл библиотеки",
        _ => source ?? string.Empty,
    };
}

/// <summary>
/// Единое описание иконки из каталога (Simple Icons, встроенный набор, свои файлы и иконки из EXE).
/// </summary>
public sealed record CatalogIcon
{
    /// <summary>Источник: "si", "lu", "file", "exe" или "lib".</summary>
    public required string Source { get; init; }

    /// <summary>Slug иконки (например, "github" или "folder").</summary>
    public required string Slug { get; init; }

    /// <summary>Отображаемое название.</summary>
    public required string Title { get; init; }

    /// <summary>Фирменный цвет в формате RRGGBB без '#'.</summary>
    public required string Hex { get; init; }

    /// <summary>Ссылка на исходник (используется для Simple Icons).</summary>
    public string? SourceUrl { get; init; }

    /// <summary>Ключевые слова (для встроенных иконок) — RU/EN.</summary>
    public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Путь к локальному файлу для «нативных» иконок: .ico из библиотеки, исходный .exe/.dll
    /// или файл изображения. Для иконок каталога (SVG) — null.
    /// </summary>
    public string? FilePath { get; init; }

    /// <summary>Индекс иконки внутри исполняемого файла (для источника exe).</summary>
    public int IconIndex { get; init; }

    /// <summary>
    /// Ключ избранного, если он отличается от <see cref="Key"/> (например, у файла библиотеки — "lib:default/music.ico").
    /// </summary>
    public string? FavoriteKeyOverride { get; init; }

    /// <summary>Уникальный ключ "источник:slug".</summary>
    [JsonIgnore]
    public string Key => $"{Source}:{Slug}";

    /// <summary>Ключ для списка избранного в настройках.</summary>
    [JsonIgnore]
    public string FavoriteKey => string.IsNullOrWhiteSpace(FavoriteKeyOverride) ? Key : FavoriteKeyOverride;

    [JsonIgnore]
    public string SourceDisplayName => IconSources.GetDisplayName(Source);

    /// <summary>Иконка задана локальным файлом (.ico, .exe, .png и т.п.), а не SVG из каталога.</summary>
    [JsonIgnore]
    public bool HasLocalFile => !string.IsNullOrWhiteSpace(FilePath);

    /// <summary>Ссылка «Открыть на simpleicons.org».</summary>
    [JsonIgnore]
    public string SimpleIconsUrl => $"https://simpleicons.org/?q={Uri.EscapeDataString(Slug)}";
}
