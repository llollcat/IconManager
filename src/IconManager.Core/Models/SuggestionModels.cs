namespace IconManager.Core.Models;

public enum SuggestionKind
{
    None,

    /// <summary>Иконка берётся из исполняемого файла внутри папки.</summary>
    Executable,

    CategoryHint,
    BrandHint,
    BrandFallback,
    ExactMatch,
    TokenMatch,
    Fuzzy,
    Extension,
    Generic,
}

/// <summary>Результат подбора иконки для папки.</summary>
public sealed record SuggestionResult
{
    public CatalogIcon? Icon { get; init; }

    public string Reason { get; init; } = string.Empty;

    public SuggestionKind Kind { get; init; }

    /// <summary>Путь к EXE/DLL, из которого нужно взять иконку (для <see cref="SuggestionKind.Executable"/>).</summary>
    public string? ExecutablePath { get; init; }

    /// <summary>Индекс иконки внутри исполняемого файла.</summary>
    public int ExecutableIconIndex { get; init; }

    public bool HasIcon => Icon is not null || !string.IsNullOrWhiteSpace(ExecutablePath);

    public static SuggestionResult None { get; } = new() { Reason = "Иконка не подобрана", Kind = SuggestionKind.None };
}

/// <summary>Сигналы содержимого папки, влияющие на подбор (с меньшим весом, чем имя).</summary>
public sealed record FolderSignals(
    IReadOnlyDictionary<string, int> Extensions,
    bool HasGitFolder,
    IReadOnlyList<string>? Executables = null)
{
    public static FolderSignals Empty { get; } = new(new Dictionary<string, int>(), false, Array.Empty<string>());

    /// <summary>Найденные в папке исполняемые файлы (без установщиков и служебных утилит).</summary>
    public IReadOnlyList<string> ExecutableFiles => Executables ?? Array.Empty<string>();

    public bool HasExecutable => ExecutableFiles.Count > 0;
}
