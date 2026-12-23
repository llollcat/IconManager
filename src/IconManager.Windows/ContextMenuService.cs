using System.Security;
using IconManager.Core.Services;
using Microsoft.Win32;

namespace IconManager.Windows;

/// <summary>
/// Классические verb'ы контекстного меню в HKCU:
/// HKCU\Software\Classes\Directory\shell\IconManager.ChangeIcon — для обычных папок
/// (не для виртуальных папок вроде Корзины),
/// HKCU\Software\Classes\lnkfile\shell\IconManager.ChangeIcon — для ярлыков (.lnk).
/// У обоих MultiSelectModel=Player и команда "IconManager.exe" --context-menu "%1".
/// Старый ключ Folder\shell при регистрации/удалении очищается, чтобы пункт не оставался у Корзины.
/// </summary>
public sealed class ContextMenuService
{
    public const string DefaultVerbKeyPath = @"Software\Classes\Directory\shell\IconManager.ChangeIcon";
    public const string DefaultShortcutVerbKeyPath = @"Software\Classes\lnkfile\shell\IconManager.ChangeIcon";
    public const string LegacyFolderVerbKeyPath = @"Software\Classes\Folder\shell\IconManager.ChangeIcon";
    public const string MenuText = "Изменить иконки…";

    private readonly string _verbKeyPath;
    private readonly string? _shortcutVerbKeyPath;
    private readonly string? _legacyVerbKeyPath;
    private readonly Logger? _logger;

    public string VerbKeyPath => _verbKeyPath;

    /// <summary>Ключ пункта меню для ярлыков (null, если сервис создан с одним изолированным ключом).</summary>
    public string? ShortcutVerbKeyPath => _shortcutVerbKeyPath;

    private IEnumerable<string> VerbKeyPaths
    {
        get
        {
            yield return _verbKeyPath;
            if (_shortcutVerbKeyPath is not null)
            {
                yield return _shortcutVerbKeyPath;
            }
        }
    }

    /// <param name="verbKeyPath">
    /// Путь ключа относительно HKCU (для тестов можно указать отдельный ключ).
    /// Если не указан — используются штатные ключи для папок и ярлыков.
    /// </param>
    /// <param name="logger">Журнал.</param>
    /// <param name="shortcutVerbKeyPath">
    /// Путь ключа для ярлыков (для тестов). Если <paramref name="verbKeyPath"/> не задан, по умолчанию
    /// используется <see cref="DefaultShortcutVerbKeyPath"/>; если задан только основной ключ — ярлыки не трогаем.
    /// </param>
    /// <param name="legacyVerbKeyPath">Старый ключ для очистки (для тестов; по умолчанию — Folder\shell только при штатном основном ключе).</param>
    public ContextMenuService(
        string? verbKeyPath = null,
        Logger? logger = null,
        string? shortcutVerbKeyPath = null,
        string? legacyVerbKeyPath = null)
    {
        if (string.IsNullOrWhiteSpace(verbKeyPath))
        {
            _verbKeyPath = DefaultVerbKeyPath;
            _shortcutVerbKeyPath = string.IsNullOrWhiteSpace(shortcutVerbKeyPath)
                ? DefaultShortcutVerbKeyPath
                : shortcutVerbKeyPath;
            _legacyVerbKeyPath = legacyVerbKeyPath ?? LegacyFolderVerbKeyPath;
        }
        else
        {
            _verbKeyPath = verbKeyPath;
            _shortcutVerbKeyPath = string.IsNullOrWhiteSpace(shortcutVerbKeyPath) ? null : shortcutVerbKeyPath;
            _legacyVerbKeyPath = string.IsNullOrWhiteSpace(legacyVerbKeyPath) ? null : legacyVerbKeyPath;
        }

        _logger = logger;
    }

    /// <summary>Ожидаемая команда запуска.</summary>
    public static string BuildCommand(string exePath) => $"\"{exePath}\" --context-menu \"%1\"";

    /// <summary>Регистрирует пункты меню для указанного exe (перезаписывает прежние значения).</summary>
    public void Register(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
        {
            throw new ArgumentException("Не указан путь к исполняемому файлу.", nameof(exePath));
        }

        try
        {
            foreach (var keyPath in VerbKeyPaths)
            {
                WriteVerb(keyPath, exePath);
            }

            if (_legacyVerbKeyPath is not null)
            {
                Registry.CurrentUser.DeleteSubKeyTree(_legacyVerbKeyPath, throwOnMissingSubKey: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or InvalidOperationException or ArgumentException)
        {
            _logger?.Error("Не удалось зарегистрировать пункт контекстного меню", ex);
            throw new ContextMenuException("Не удалось добавить пункт «Изменить иконки…» в контекстное меню.", ex);
        }

        NativeMethods.NotifyAssociationsChanged();
        _logger?.Info($"Пункт контекстного меню зарегистрирован: {string.Join(", ", VerbKeyPaths)} → {exePath}");
    }

    private static void WriteVerb(string keyPath, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true)
            ?? throw new InvalidOperationException("Не удалось создать ключ реестра.");

        key.SetValue(null, MenuText, RegistryValueKind.String);
        key.SetValue("MUIVerb", MenuText, RegistryValueKind.String);
        key.SetValue("MultiSelectModel", "Player", RegistryValueKind.String);
        key.SetValue("Icon", $"\"{exePath}\",0", RegistryValueKind.String);

        using var commandKey = key.CreateSubKey("command", writable: true)
            ?? throw new InvalidOperationException("Не удалось создать подраздел command.");
        commandKey.SetValue(null, BuildCommand(exePath), RegistryValueKind.String);
    }

    /// <summary>Полностью удаляет ключи пунктов меню (рекурсивно) и уведомляет оболочку.</summary>
    public void Unregister()
    {
        var existed = VerbKeyPaths.Any(KeyExists) ||
                      (_legacyVerbKeyPath is not null && KeyExists(_legacyVerbKeyPath));
        try
        {
            foreach (var keyPath in VerbKeyPaths)
            {
                Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
            }

            if (_legacyVerbKeyPath is not null)
            {
                Registry.CurrentUser.DeleteSubKeyTree(_legacyVerbKeyPath, throwOnMissingSubKey: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or ArgumentException)
        {
            _logger?.Error("Не удалось удалить пункт контекстного меню", ex);
            throw new ContextMenuException("Не удалось удалить пункт «Изменить иконки…» из контекстного меню.", ex);
        }

        if (existed)
        {
            NativeMethods.NotifyAssociationsChanged();
            _logger?.Info($"Пункт контекстного меню удалён: {string.Join(", ", VerbKeyPaths)}");
        }
    }

    /// <summary>Проверяет, зарегистрированы ли пункты (и совпадают ли команды с ожидаемыми для exePath).</summary>
    public bool IsRegistered(string? exePath = null)
    {
        // Оставшийся старый ключ Folder\shell показывает пункт у Корзины — требуем перерегистрацию.
        if (_legacyVerbKeyPath is not null && KeyExists(_legacyVerbKeyPath))
        {
            return false;
        }

        foreach (var keyPath in VerbKeyPaths)
        {
            if (!IsKeyRegistered(keyPath, exePath))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsKeyRegistered(string keyPath, string? exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
            if (key is null)
            {
                return false;
            }

            if (exePath is null)
            {
                return true;
            }

            using var commandKey = key.OpenSubKey("command", writable: false);
            var command = commandKey?.GetValue(null) as string;
            return CommandsEqual(command, BuildCommand(exePath));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }

    /// <summary>Текущая команда из реестра для папок (или null).</summary>
    public string? GetRegisteredCommand()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_verbKeyPath + @"\command", writable: false);
            return key?.GetValue(null) as string;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            return null;
        }
    }

    /// <summary>Включает или выключает пункты меню.</summary>
    public void Sync(string exePath, bool enabled)
    {
        if (enabled)
        {
            Register(exePath);
        }
        else
        {
            Unregister();
        }
    }

    private static bool KeyExists(string keyPath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
            return key is not null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or ArgumentException)
        {
            return false;
        }
    }

    private static bool CommandsEqual(string? a, string? b) =>
        string.Equals(NormalizeCommand(a), NormalizeCommand(b), StringComparison.OrdinalIgnoreCase);

    private static string NormalizeCommand(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return string.Empty;
        }

        // Извлекаем путь между кавычками и нормализуем его (например, короткие имена 8.3 или другой регистр).
        var text = command.Trim();
        if (text.StartsWith('"'))
        {
            var closing = text.IndexOf('"', 1);
            if (closing > 1)
            {
                var path = text[1..closing];
                try
                {
                    path = Path.GetFullPath(path);
                }
                catch
                {
                    // Оставляем как есть.
                }

                return $"\"{path}\"{text[(closing + 1)..]}";
            }
        }

        return text;
    }
}

/// <summary>Ошибка работы с контекстным меню.</summary>
public sealed class ContextMenuException : Exception
{
    public ContextMenuException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }
}
