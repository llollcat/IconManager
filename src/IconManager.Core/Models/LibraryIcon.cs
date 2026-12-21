namespace IconManager.Core.Models;

using IconManager.Core.Services;

/// <summary>
/// Иконка, доступная в библиотеке: либо вариант из library.json, либо файл .ico,
/// найденный в папке библиотеки (включая папку default и пользовательские подпапки).
/// </summary>
public sealed record LibraryIcon
{
    /// <summary>Ключ для списка избранного: "lib:&lt;относительный путь&gt;".</summary>
    public required string FavoriteKey { get; init; }

    /// <summary>Отображаемое название.</summary>
    public required string Title { get; init; }

    /// <summary>Относительный путь внутри папки библиотеки (через '/'), например "icons/si-github-tile.ico".</summary>
    public required string RelativePath { get; init; }

    /// <summary>Полный путь к файлу .ico.</summary>
    public required string FullPath { get; init; }

    /// <summary>Путь к исходному SVG рядом с иконкой (если есть).</summary>
    public string? SvgPath { get; init; }

    /// <summary>Папка внутри библиотеки (относительный путь через '/'), пусто для корня.</summary>
    public string Folder { get; init; } = string.Empty;

    /// <summary>Источник: "si", "lu", "file", "exe" или "lib".</summary>
    public string Source { get; init; } = IconSources.LibraryFile;

    /// <summary>Slug иконки (для записей library.json или файлов в default).</summary>
    public string? Slug { get; init; }

    /// <summary>Пользовательская иконка (свой файл или из EXE/DLL).</summary>
    public bool IsCustom { get; init; }

    /// <summary>Иконка лежит в папке default и соответствует встроенному набору.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Фирменный цвет (для default-иконок из манифеста).</summary>
    public string Hex { get; init; } = ColorHex.Default;

    /// <summary>Ключевые слова (для поиска по default-иконкам).</summary>
    public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();

    /// <summary>Исходный файл для своих иконок.</summary>
    public string? Origin { get; init; }

    /// <summary>Запись library.json, если иконка зарегистрирована в индексе библиотеки.</summary>
    public LibraryEntry? Entry { get; init; }

    /// <summary>Подпись источника для интерфейса.</summary>
    public string SourceLabel => IsDefault
        ? "Иконка по умолчанию"
        : Source switch
        {
            IconSources.SimpleIcons => "Сохранённая иконка Simple Icons",
            IconSources.Bundled => "Сохранённая встроенная иконка",
            IconSources.OwnFile => "Своя иконка из файла",
            IconSources.Executable => "Иконка из EXE/DLL",
            IconSources.LibraryFile => "Файл библиотеки",
            _ => GetSourceName(Source),
        };

    /// <summary>Подпись папки внутри библиотеки.</summary>
    public string FolderLabel => string.IsNullOrEmpty(Folder) ? "корень библиотеки" : Folder;

    public static string MakeFavoriteKey(string relativePath) =>
        "lib:" + relativePath.Replace('\\', '/').TrimStart('/');

    /// <summary>Представление иконки библиотеки в виде элемента каталога (для выбора/применения).</summary>
    public CatalogIcon ToCatalogIcon() => new()
    {
        Source = IsDefault ? IconSources.Bundled : Source,
        Slug = IsDefault
            ? (string.IsNullOrWhiteSpace(Slug) ? Path.GetFileNameWithoutExtension(FullPath) : Slug!)
            : (string.IsNullOrWhiteSpace(Slug) ? Path.GetFileNameWithoutExtension(FullPath) : Slug!),
        Title = Title,
        Hex = ColorHex.Normalize(Hex),
        Keywords = Keywords,
        FilePath = FullPath,
        FavoriteKeyOverride = FavoriteKey,
    };

    private static string GetSourceName(string source) => IconSources.GetDisplayName(source);
}

/// <summary>Запись манифеста default\index.json: метаданные встроенной иконки, лежащей в папке default.</summary>
public sealed class DefaultIconRecord
{
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Hex { get; set; } = ColorHex.Default;
    public List<string> Keywords { get; set; } = new();
}
