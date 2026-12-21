namespace IconManager.Core.Services;

/// <summary>Пути хранения данных приложения (без базы данных — только JSON и файлы).</summary>
public sealed class AppPaths
{
    public string RootDirectory { get; }
    public string SettingsFile => Path.Combine(RootDirectory, "settings.json");
    public string CacheDirectory => Path.Combine(RootDirectory, "cache");
    public string LogsDirectory => Path.Combine(RootDirectory, "logs");
    public string SimpleIconsIndexCacheFile => Path.Combine(CacheDirectory, "simple-icons.json");
    public string SimpleIconsSvgCacheDirectory => Path.Combine(CacheDirectory, "svg");

    public AppPaths(string rootDirectory)
    {
        RootDirectory = Path.GetFullPath(rootDirectory);
    }

    public static AppPaths Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Icon Manager"));

    /// <summary>Библиотека по умолчанию: «Документы\Icon Manager» (учитывает перенос «Документов» в OneDrive).</summary>
    public static string GetDefaultLibraryPath()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(documents))
        {
            documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        }

        return Path.Combine(documents, "Icon Manager");
    }
}
