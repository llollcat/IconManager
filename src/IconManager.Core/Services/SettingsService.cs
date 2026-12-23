using System.Text;
using System.Text.Json;
using IconManager.Core.Models;

namespace IconManager.Core.Services;

/// <summary>Загрузка и сохранение настроек в %LOCALAPPDATA%\Icon Manager\settings.json.</summary>
public sealed class SettingsService
{
    private readonly string _settingsFilePath;
    private readonly object _sync = new();

    public string SettingsFilePath => _settingsFilePath;
    public AppSettings Current { get; private set; } = new();

    public event Action<AppSettings>? Changed;

    public SettingsService(string baseDirectory)
    {
        _settingsFilePath = Path.Combine(Path.GetFullPath(baseDirectory), "settings.json");
    }

    /// <summary>Загружает настройки с диска (при отсутствии/ошибке — значения по умолчанию).</summary>
    public AppSettings Load()
    {
        lock (_sync)
        {
            AppSettings settings;
            try
            {
                if (File.Exists(_settingsFilePath))
                {
                    var json = File.ReadAllText(_settingsFilePath, Encoding.UTF8);
                    settings = JsonSerializer.Deserialize<AppSettings>(json, JsonDefaults.Options) ?? new AppSettings();
                }
                else
                {
                    settings = new AppSettings();
                }
            }
            catch
            {
                settings = new AppSettings();
            }

            Normalize(settings);
            Current = settings;
        }

        return Current;
    }

    /// <summary>Сохраняет текущие настройки.</summary>
    public void Save()
    {
        lock (_sync)
        {
            try
            {
                var directory = Path.GetDirectoryName(_settingsFilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = JsonSerializer.Serialize(Current, JsonDefaults.Options);
                var temp = _settingsFilePath + ".tmp";
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                File.Move(temp, _settingsFilePath, overwrite: true);
            }
            catch
            {
                // Настройки не должны ронять приложение; ошибка записи проявится при следующем запуске.
            }
        }

        Changed?.Invoke(Current);
    }

    /// <summary>Изменяет настройки и сохраняет их.</summary>
    public void Update(Action<AppSettings> mutate)
    {
        lock (_sync)
        {
            mutate(Current);
            Normalize(Current);
        }

        Save();
    }

    /// <summary>Проверяет, добавлена ли иконка в избранное.</summary>
    public bool IsFavorite(string? key) =>
        !string.IsNullOrWhiteSpace(key) && Current.Favorites.Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>Добавляет иконку в избранное или убирает её оттуда. Возвращает новое состояние.</summary>
    public bool ToggleFavorite(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        var favorite = !IsFavorite(key);
        Update(settings =>
        {
            settings.Favorites.RemoveAll(f => string.Equals(f, key, StringComparison.OrdinalIgnoreCase));
            if (favorite)
            {
                settings.Favorites.Insert(0, key);
            }
        });

        return favorite;
    }

    private static void Normalize(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.LibraryPath))
        {
            settings.LibraryPath = AppPaths.GetDefaultLibraryPath();
        }
        else
        {
            try
            {
                // Проверяем до ExpandEnvironmentVariables: Win32-функция обрезает строку на символе NUL.
                var trimmed = settings.LibraryPath.Trim();
                if (trimmed.Contains('\0'))
                {
                    throw new ArgumentException("Недопустимый символ в пути к библиотеке.");
                }

                settings.LibraryPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(trimmed));
            }
            catch
            {
                settings.LibraryPath = AppPaths.GetDefaultLibraryPath();
            }
        }

        if (!Enum.IsDefined(settings.DefaultStyle))
        {
            settings.DefaultStyle = IconStyle.Tile;
        }

        if (!Enum.IsDefined(settings.DefaultColorMode))
        {
            settings.DefaultColorMode = DefaultColorMode.Brand;
        }

        settings.DefaultColorHex = ColorHex.Normalize(settings.DefaultColorHex);

        settings.Favorites = (settings.Favorites ?? new List<string>())
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
