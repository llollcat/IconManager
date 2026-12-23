using System.Text;
using IconManager.Core.Services;

namespace IconManager.Windows;

/// <summary>Ошибка применения иконки к папке (с понятным пользователю сообщением).</summary>
public sealed class FolderIconException : Exception
{
    public FolderIconException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }
}

public sealed record IconRemovalResult(bool HadIcon, bool IniDeleted);

public enum RepairOutcome
{
    /// <summary>В папке нет пользовательской иконки.</summary>
    NoIcon,

    /// <summary>Иконка есть, её путь актуален — ничего не меняли.</summary>
    Unchanged,

    /// <summary>Путь в desktop.ini обновлён на актуальный.</summary>
    Repaired,

    /// <summary>Файл иконки не найден ни по старому пути, ни в новой библиотеке.</summary>
    MissingTarget,
}

public sealed record RepairItemResult(RepairOutcome Outcome, string FolderPath, string Message);

public sealed record RepairProgress(int Visited, int WithIni, int Repaired, int Unchanged, int Missing, int Errors, string CurrentFolder);

public sealed record RepairReport(int Visited, int WithIni, int Repaired, int Unchanged, int Missing, int Errors, IReadOnlyList<string> Details);

/// <summary>
/// Применение и снятие иконки папки через desktop.ini (без базы данных и без резервных копий).
/// Чужие секции и ключи desktop.ini сохраняются; меняются только IconResource/IconIndex/IconFile.
/// </summary>
public sealed class FolderIconService
{
    private const string ShellClassInfo = ".ShellClassInfo";
    private const string KeyIconResource = "IconResource";
    private const string KeyIconIndex = "IconIndex";
    private const string KeyIconFile = "IconFile";
    private const int MaxTreeFolders = 20000;
    private const int MaxTreeDepth = 16;

    private readonly Logger? _logger;
    private readonly Action<string> _notifyFolderIconChanged;

    public FolderIconService(Logger? logger = null, Action<string>? notifyFolderIconChanged = null)
    {
        _logger = logger;
        _notifyFolderIconChanged = notifyFolderIconChanged ?? NativeMethods.NotifyFolderIconChanged;
    }

    public FolderGuardResult CheckFolder(string folderPath) => FolderGuard.Check(folderPath);

    /// <summary>Читает текущую пользовательскую иконку папки из desktop.ini (IconResource или устаревшие IconFile/IconIndex).</summary>
    public bool TryGetCurrentIcon(string folderPath, out IconResourceValue resource)
    {
        resource = new IconResourceValue(string.Empty, 0, string.Empty);
        try
        {
            var full = FolderGuard.NormalizeFolderPath(folderPath);
            var ini = Path.Combine(full, "desktop.ini");
            if (!File.Exists(ini))
            {
                return false;
            }

            ReadIconKeys(ini, out var iconResource, out var iconFile, out var iconIndexText);
            if (!string.IsNullOrWhiteSpace(iconResource))
            {
                resource = IconResourceValue.Parse(iconResource);
                return true;
            }

            if (!string.IsNullOrWhiteSpace(iconFile))
            {
                _ = int.TryParse(iconIndexText, out var index);
                var path = iconFile.Trim().Trim('"');
                resource = new IconResourceValue(path, index, IconResourceValue.Format(path, index));
                return true;
            }
        }
        catch
        {
            // Некорректный путь или нет доступа — считаем, что иконки нет.
        }

        return false;
    }

    /// <summary>
    /// Применяет .ico к папке: пишет IconResource в desktop.ini, выставляет атрибуты Hidden+System для файла
    /// и ReadOnly для папки, уведомляет оболочку.
    /// На съёмном носителе (или при <paramref name="portable"/> = true) иконка копируется внутрь папки
    /// скрытым файлом <see cref="PortableIcons.FolderIconFileName"/>, а в desktop.ini пишется относительный путь —
    /// такая иконка переносится вместе с папкой на другой компьютер.
    /// </summary>
    public void ApplyIcon(string folderPath, string icoPath, int index = 0, bool? portable = null)
    {
        var fullFolder = FolderGuard.NormalizeFolderPath(folderPath);
        var guard = FolderGuard.Check(fullFolder);
        if (!guard.CanModify)
        {
            throw new FolderIconException(guard.BlockReason ?? "Изменение иконки этой папки невозможно.");
        }

        if (!Directory.Exists(fullFolder))
        {
            throw new FolderIconException($"Папка не найдена: {fullFolder}");
        }

        string fullIco;
        try
        {
            fullIco = Path.GetFullPath(icoPath);
        }
        catch (Exception ex)
        {
            throw new FolderIconException($"Некорректный путь к файлу иконки: {icoPath}", ex);
        }

        if (!File.Exists(fullIco))
        {
            throw new FolderIconException($"Файл иконки не найден: {fullIco}");
        }

        var usePortable = portable ?? PortableIcons.IsRemovablePath(fullFolder);
        var portableIco = Path.Combine(fullFolder, PortableIcons.FolderIconFileName);
        var iconForIni = fullIco;

        if (usePortable)
        {
            try
            {
                PortableIcons.CopyHiddenIcon(fullIco, portableIco);
            }
            catch (IOException ex)
            {
                throw new FolderIconException($"Не удалось сохранить иконку в папке «{fullFolder}»: {ex.Message}", ex);
            }

            // Относительный путь: Проводник ищет иконку внутри самой папки.
            iconForIni = PortableIcons.FolderIconFileName;
        }

        var ini = Path.Combine(fullFolder, "desktop.ini");
        var value = IconResourceValue.Format(iconForIni, index);

        try
        {
            // Проводник или антивирус могут ненадолго открыть desktop.ini сразу после создания —
            // несколько коротких повторов защищают от случайной ошибки совместного доступа.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    PrepareDesktopIniForUnicode(ini);

                    if (!NativeMethods.WritePrivateProfileStringW(ShellClassInfo, KeyIconResource, value, ini))
                    {
                        throw new FolderIconException($"Не удалось записать desktop.ini в папке «{fullFolder}». Проверьте права на запись.");
                    }

                    // Убираем устаревшие ключи, чтобы они не конфликтовали с IconResource.
                    DeleteKey(ini, ShellClassInfo, KeyIconIndex);
                    DeleteKey(ini, ShellClassInfo, KeyIconFile);

                    var actual = ReadIniValue(ini, ShellClassInfo, KeyIconResource);
                    if (!string.Equals(actual, value, StringComparison.Ordinal))
                    {
                        throw new FolderIconException($"Не удалось сохранить иконку в desktop.ini папки «{fullFolder}».");
                    }

                    File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);

                    var folderAttributes = File.GetAttributes(fullFolder);
                    if ((folderAttributes & FileAttributes.ReadOnly) == 0)
                    {
                        File.SetAttributes(fullFolder, folderAttributes | FileAttributes.ReadOnly);
                    }

                    break;
                }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 4)
                {
                    Thread.Sleep(50 * attempt);
                }
            }
        }
        catch (FolderIconException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new FolderIconException($"Нет прав на запись в папку «{fullFolder}».", ex);
        }
        catch (IOException ex)
        {
            throw new FolderIconException($"Не удалось изменить иконку папки «{fullFolder}»: {ex.Message}", ex);
        }

        if (!usePortable)
        {
            // Если раньше иконка была портативной, убираем оставшийся служебный файл.
            PortableIcons.TryDeleteHiddenIcon(portableIco);
        }

        _notifyFolderIconChanged(fullFolder);
        _logger?.Info($"Иконка применена: {fullFolder} → {value}{(usePortable ? " (портативная)" : string.Empty)}");
    }

    /// <summary>
    /// Возвращает стандартную иконку: удаляет IconResource/IconIndex/IconFile из [.ShellClassInfo].
    /// Если в desktop.ini не осталось других данных — файл удаляется, а с папки снимается ReadOnly.
    /// </summary>
    public IconRemovalResult RemoveIcon(string folderPath, bool throwOnGuardError = false)
    {
        var fullFolder = FolderGuard.NormalizeFolderPath(folderPath);
        var guard = FolderGuard.Check(fullFolder);
        if (!guard.CanModify)
        {
            if (throwOnGuardError)
            {
                throw new FolderIconException(guard.BlockReason ?? "Изменение иконки этой папки невозможно.");
            }

            return new IconRemovalResult(false, false);
        }

        if (!Directory.Exists(fullFolder))
        {
            if (throwOnGuardError)
            {
                throw new FolderIconException($"Папка не найдена: {fullFolder}");
            }

            return new IconRemovalResult(false, false);
        }

        var ini = Path.Combine(fullFolder, "desktop.ini");
        if (!File.Exists(ini))
        {
            return new IconRemovalResult(false, false);
        }

        var hadIcon = false;
        var iniDeleted = false;
        var referencesPortableIcon = false;
        try
        {
            // Приводим desktop.ini к UTF-16 LE до чтения и записи: иначе файлы в UTF-8 с BOM
            // читаются INI-API как ANSI, и чужие ключи/секции могут быть потеряны.
            PrepareDesktopIniForUnicode(ini);

            ReadIconKeys(ini, out var iconResource, out var iconFile, out var iconIndex);
            hadIcon =
                !string.IsNullOrWhiteSpace(iconResource) ||
                !string.IsNullOrWhiteSpace(iconFile) ||
                !string.IsNullOrWhiteSpace(iconIndex);

            var parsedResource = IconResourceValue.Parse(iconResource);
            referencesPortableIcon =
                string.Equals(parsedResource.Path, PortableIcons.FolderIconFileName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(iconFile.Trim().Trim('"'), PortableIcons.FolderIconFileName, StringComparison.OrdinalIgnoreCase);

            DeleteKey(ini, ShellClassInfo, KeyIconResource);
            DeleteKey(ini, ShellClassInfo, KeyIconIndex);
            DeleteKey(ini, ShellClassInfo, KeyIconFile);

            if (IsIniEmpty(ini))
            {
                File.SetAttributes(ini, FileAttributes.Normal);
                File.Delete(ini);
                iniDeleted = true;

                var folderAttributes = File.GetAttributes(fullFolder);
                if ((folderAttributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(fullFolder, folderAttributes & ~FileAttributes.ReadOnly);
                }
            }
            else
            {
                // В desktop.ini остались чужие данные (например, LocalizedResourceName или другие секции) — сохраняем файл.
                File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new FolderIconException($"Нет прав на изменение папки «{fullFolder}».", ex);
        }
        catch (IOException ex)
        {
            throw new FolderIconException($"Не удалось вернуть стандартную иконку папки «{fullFolder}»: {ex.Message}", ex);
        }

        if (referencesPortableIcon)
        {
            PortableIcons.TryDeleteHiddenIcon(PortableIcons.GetFolderIconPath(fullFolder));
        }

        _notifyFolderIconChanged(fullFolder);
        _logger?.Info($"Иконка снята: {fullFolder} (была иконка: {hadIcon}, desktop.ini удалён: {iniDeleted}).");
        return new IconRemovalResult(hadIcon, iniDeleted);
    }

    /// <summary>
    /// Починка одной папки: если путь к .ico устарел (библиотека перенесена), обновляет его в desktop.ini.
    /// </summary>
    public RepairItemResult RepairFolder(string folderPath, string? oldLibraryRoot, string newLibraryRoot, string newIconsDirectory)
    {
        var fullFolder = FolderGuard.NormalizeFolderPath(folderPath);
        if (!TryGetCurrentIcon(fullFolder, out var current) || string.IsNullOrWhiteSpace(current.Path))
        {
            return new RepairItemResult(RepairOutcome.NoIcon, fullFolder, "Пользовательская иконка не задана.");
        }

        // Портативная иконка хранится внутри самой папки относительным путём — переносить нечего.
        if (!Path.IsPathRooted(current.Path))
        {
            var resolved = Path.Combine(fullFolder, current.Path);
            return File.Exists(resolved)
                ? new RepairItemResult(RepairOutcome.Unchanged, fullFolder, "Портативная иконка в папке.")
                : new RepairItemResult(RepairOutcome.MissingTarget, fullFolder, $"Файл иконки не найден: {resolved}");
        }

        if (LibraryPathRepair.TryRemapIconPath(current.Path, oldLibraryRoot, newLibraryRoot, newIconsDirectory, out var newPath))
        {
            try
            {
                ApplyIcon(fullFolder, newPath, current.Index);
                return new RepairItemResult(RepairOutcome.Repaired, fullFolder, $"{current.Path} → {newPath}");
            }
            catch (Exception ex) when (ex is FolderIconException or IOException or UnauthorizedAccessException)
            {
                return new RepairItemResult(RepairOutcome.Unchanged, fullFolder, $"Не удалось обновить: {ex.Message}");
            }
        }

        if (File.Exists(current.Path))
        {
            return new RepairItemResult(RepairOutcome.Unchanged, fullFolder, "Путь актуален.");
        }

        return new RepairItemResult(RepairOutcome.MissingTarget, fullFolder, $"Файл иконки не найден: {current.Path}");
    }

    /// <summary>
    /// Рекурсивно сканирует дерево папок и исправляет устаревшие пути к иконкам после переноса библиотеки.
    /// </summary>
    public RepairReport RepairTree(
        string rootFolder,
        string? oldLibraryRoot,
        string newLibraryRoot,
        string newIconsDirectory,
        IProgress<RepairProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var root = FolderGuard.NormalizeFolderPath(rootFolder);
        if (!Directory.Exists(root))
        {
            throw new FolderIconException($"Папка не найдена: {root}");
        }

        var details = new List<string>();
        int visited = 0, withIni = 0, repaired = 0, unchanged = 0, missing = 0, errors = 0;

        var stack = new Stack<(string Path, int Depth)>();
        stack.Push((root, 0));
        var lastReport = 0;

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (dir, depth) = stack.Pop();
            visited++;

            try
            {
                if (File.Exists(Path.Combine(dir, "desktop.ini")))
                {
                    withIni++;
                    var result = RepairFolder(dir, oldLibraryRoot, newLibraryRoot, newIconsDirectory);
                    switch (result.Outcome)
                    {
                        case RepairOutcome.Repaired:
                            repaired++;
                            if (details.Count < 200)
                            {
                                details.Add($"Исправлено: {dir} ({result.Message})");
                            }

                            break;
                        case RepairOutcome.Unchanged:
                            unchanged++;
                            break;
                        case RepairOutcome.MissingTarget:
                            missing++;
                            if (details.Count < 200)
                            {
                                details.Add($"Не найден файл: {dir} ({result.Message})");
                            }

                            break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FolderIconException)
            {
                errors++;
                if (details.Count < 200)
                {
                    details.Add($"Ошибка: {dir} ({ex.Message})");
                }
            }

            if (progress is not null && (visited - lastReport >= 20 || stack.Count == 0))
            {
                lastReport = visited;
                progress.Report(new RepairProgress(visited, withIni, repaired, unchanged, missing, errors, dir));
            }

            if (depth >= MaxTreeDepth || visited > MaxTreeFolders)
            {
                continue;
            }

            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    try
                    {
                        var attributes = File.GetAttributes(sub);
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        stack.Push((sub, depth + 1));
                    }
                    catch
                    {
                        // Подпапка недоступна — пропускаем.
                    }
                }
            }
            catch
            {
                // Нет доступа к списку подпапок — пропускаем ветку.
            }
        }

        _logger?.Info($"Починка иконок в «{root}»: проверено {visited}, с desktop.ini {withIni}, исправлено {repaired}, без изменений {unchanged}, без файла {missing}, ошибок {errors}.");
        return new RepairReport(visited, withIni, repaired, unchanged, missing, errors, details);
    }

    private static string ReadIniValue(string iniPath, string section, string key)
    {
        var buffer = new StringBuilder(1024);
        var length = NativeMethods.GetPrivateProfileStringW(section, key, string.Empty, buffer, (uint)buffer.Capacity, iniPath);
        return length > 0 ? buffer.ToString() : string.Empty;
    }

    /// <summary>
    /// Читает ключи иконки из [.ShellClassInfo]. Для файлов в UTF-8 с BOM или UTF-16 BE,
    /// которые INI-API не понимает, используется запасной разбор текста.
    /// </summary>
    private static void ReadIconKeys(string iniPath, out string iconResource, out string iconFile, out string iconIndex)
    {
        iconResource = ReadIniValue(iniPath, ShellClassInfo, KeyIconResource);
        iconFile = ReadIniValue(iniPath, ShellClassInfo, KeyIconFile);
        iconIndex = ReadIniValue(iniPath, ShellClassInfo, KeyIconIndex);

        if (iconResource.Length > 0 || iconFile.Length > 0 || iconIndex.Length > 0)
        {
            return;
        }

        var text = TryReadNonNativeIniText(iniPath);
        if (text is null)
        {
            return;
        }

        iconResource = ParseIniValueFromText(text, ShellClassInfo, KeyIconResource);
        iconFile = ParseIniValueFromText(text, ShellClassInfo, KeyIconFile);
        iconIndex = ParseIniValueFromText(text, ShellClassInfo, KeyIconIndex);
    }

    private static string? TryReadNonNativeIniText(string iniPath)
    {
        try
        {
            var bytes = File.ReadAllBytes(iniPath);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string ParseIniValueFromText(string text, string section, string key)
    {
        var inSection = false;
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';'))
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inSection = string.Equals(line[1..^1].Trim(), section, StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inSection)
            {
                continue;
            }

            var equals = line.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            if (string.Equals(line[..equals].Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                return line[(equals + 1)..].Trim();
            }
        }

        return string.Empty;
    }

    private static void DeleteKey(string iniPath, string section, string key)
    {
        NativeMethods.WritePrivateProfileStringW(section, key, null, iniPath);
    }

    /// <summary>
    /// WritePrivateProfileStringW создаёт новый файл в ANSI-кодировке, что портит не-ASCII пути.
    /// Поэтому перед записью файл приводится к UTF-16 LE с BOM; существующее содержимое конвертируется без потерь.
    /// </summary>
    private static void PrepareDesktopIniForUnicode(string iniPath)
    {
        var utf16 = new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: false);

        const string emptyIniTemplate = "[" + ShellClassInfo + "]\r\n";
        if (!File.Exists(iniPath))
        {
            // Пустой файл с одним BOM заставил бы WritePrivateProfileStringW начать с пустой строки;
            // заранее создаём секцию, чтобы desktop.ini получился аккуратным.
            File.WriteAllText(iniPath, emptyIniTemplate, utf16);
            return;
        }

        ClearReadOnly(iniPath);
        var bytes = File.ReadAllBytes(iniPath);
        if (bytes.Length == 0)
        {
            File.WriteAllText(iniPath, emptyIniTemplate, utf16);
            return;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            // Уже UTF-16 LE с BOM — WritePrivateProfileStringW продолжит запись в той же кодировке.
            // Атрибут ReadOnly мог быть выставлен проводником или пользователем — снимаем его на время записи.
            ClearReadOnly(iniPath);
            return;
        }

        string text;
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            // UTF-16 BE с BOM: Windows INI API понимает только UTF-16 LE и ANSI — перекодируем.
            text = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }
        else
        {
            try
            {
                var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
                text = strictUtf8.GetString(bytes, offset, bytes.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                text = DecodeAnsi(bytes);
            }
        }

        // Символ U+FEFF в начале текста не должен попасть в имя первой секции.
        text = text.TrimStart('\uFEFF');
        File.WriteAllText(iniPath, text, utf16);
    }

    private static string DecodeAnsi(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return string.Empty;
        }

        var required = NativeMethods.MultiByteToWideChar(0, 0, bytes, bytes.Length, null, 0);
        if (required <= 0)
        {
            return Encoding.Latin1.GetString(bytes);
        }

        var chars = new char[required];
        var written = NativeMethods.MultiByteToWideChar(0, 0, bytes, bytes.Length, chars, chars.Length);
        return written > 0 ? new string(chars, 0, written) : Encoding.Latin1.GetString(bytes);
    }

    private static bool IsIniEmpty(string iniPath)
    {
        var names = new StringBuilder(4096);
        var count = NativeMethods.GetPrivateProfileSectionNamesW(names, (uint)names.Capacity, iniPath);
        if (count == 0)
        {
            return true;
        }

        var sections = names.ToString().Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var sectionBuffer = new StringBuilder(16384);
        foreach (var section in sections)
        {
            var written = NativeMethods.GetPrivateProfileSectionW(section, sectionBuffer, (uint)sectionBuffer.Capacity, iniPath);
            if (written > 0)
            {
                return false;
            }
        }

        return true;
    }

    private static void ClearReadOnly(string filePath)
    {
        var attributes = File.GetAttributes(filePath);
        if ((attributes & FileAttributes.ReadOnly) != 0)
        {
            File.SetAttributes(filePath, attributes & ~FileAttributes.ReadOnly);
        }
    }
}
