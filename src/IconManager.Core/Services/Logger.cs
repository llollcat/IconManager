using System.Text;

namespace IconManager.Core.Services;

/// <summary>Простой файловый логгер (%LOCALAPPDATA%\Icon Manager\logs\app.log) без внешних зависимостей.</summary>
public sealed class Logger
{
    private readonly string _logFilePath;
    private readonly object _sync = new();
    private const long MaxLogBytes = 2 * 1024 * 1024;

    public string LogFilePath => _logFilePath;

    public Logger(string logFilePath)
    {
        _logFilePath = logFilePath;
    }

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}: {exception.GetType().Name}: {exception.Message}");

    private void Write(string level, string message)
    {
        try
        {
            lock (_sync)
            {
                var directory = Path.GetDirectoryName(_logFilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                if (File.Exists(_logFilePath) && new FileInfo(_logFilePath).Length > MaxLogBytes)
                {
                    var old = _logFilePath + ".old";
                    File.Move(_logFilePath, old, overwrite: true);
                }

                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(_logFilePath, line, new UTF8Encoding(false));
            }
        }
        catch
        {
            // Логирование не должно ломать работу приложения.
        }
    }
}
