using System.Diagnostics;

namespace IconManager.Windows;

/// <summary>Вспомогательные операции с Проводником Windows.</summary>
public static class ExplorerService
{
    /// <summary>Перезапускает explorer.exe (все окна Проводника закроются и откроются заново).</summary>
    public static void RestartExplorer()
    {
        foreach (var process in Process.GetProcessesByName("explorer"))
        {
            try
            {
                process.Kill(entireProcessTree: false);
                process.WaitForExit(3000);
            }
            catch
            {
                // Процесс мог уже завершиться.
            }
            finally
            {
                process.Dispose();
            }
        }

        // Обычно оболочка перезапускается сама (AutoRestartShell). Ждём этого, иначе запускаем Проводник вручную.
        var deadline = DateTime.UtcNow.AddMilliseconds(2600);
        while (DateTime.UtcNow < deadline)
        {
            Thread.Sleep(250);
            var running = Process.GetProcessesByName("explorer");
            var any = running.Length > 0;
            foreach (var p in running)
            {
                p.Dispose();
            }

            if (any)
            {
                // Даём оболочке время поднять панель задач.
                Thread.Sleep(500);
                return;
            }
        }

        Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
    }

    /// <summary>Открывает папку в Проводнике.</summary>
    public static void OpenFolder(string folderPath)
    {
        if (!Directory.Exists(folderPath))
        {
            throw new DirectoryNotFoundException($"Папка не найдена: {folderPath}");
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folderPath}\"") { UseShellExecute = true });
    }
}
