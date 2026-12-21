using IconManager.App.Services;
using IconManager.Core.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace IconManager.App;

/// <summary>
/// Точка входа. Обеспечивает однократный запуск: при повторном запуске (например, из контекстного меню
/// для нескольких папок) пути передаются первому экземпляру через именованный канал, а активация перенаправляется.
/// </summary>
public static class Program
{
    public const string InstanceKey = "IconManager.Main.Instance";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();

            var initialFolders = ContextMenuArguments.ExtractFolders(args);
            var mainInstance = AppInstance.FindOrRegisterForKey(InstanceKey);

            if (!mainInstance.IsCurrent)
            {
                // Вторичный экземпляр: передаём папки первому и перенаправляем активацию.
                var sent = ActivationPipeClient.SendAsync(initialFolders, TimeSpan.FromMilliseconds(1800)).GetAwaiter().GetResult();
                if (!sent && initialFolders.Count > 0)
                {
                    // Первый экземпляр мог ещё не поднять канал — одна повторная попытка.
                    Thread.Sleep(350);
                    ActivationPipeClient.SendAsync(initialFolders, TimeSpan.FromMilliseconds(1500)).GetAwaiter().GetResult();
                }

                try
                {
                    var activatedArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
                    using var done = new ManualResetEventSlim(false);
                    mainInstance.RedirectActivationToAsync(activatedArgs).AsTask().ContinueWith(_ => done.Set());
                    done.Wait(TimeSpan.FromMilliseconds(3000));
                }
                catch
                {
                    // Даже если перенаправление не удалось, папки уже переданы через канал.
                }

                return 0;
            }

            // Первый экземпляр: поднимаем канал и запускаем приложение.
            var inbox = new ActivationInbox();
            var server = new ActivationPipeServer();
            server.FoldersReceived += inbox.Enqueue;
            server.Start();

            var startupState = new StartupState(inbox, initialFolders, server);

            Application.Start(p =>
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App(startupState);
            });

            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Icon Manager", "logs");
                Directory.CreateDirectory(logDir);
                File.AppendAllText(
                    Path.Combine(logDir, "startup-error.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}{Environment.NewLine}");
            }
            catch
            {
                // Нечего больше сделать.
            }

            return 1;
        }
    }
}

/// <summary>Данные, передаваемые из Program в App до старта UI.</summary>
public sealed record StartupState(ActivationInbox Inbox, IReadOnlyList<string> InitialFolders, ActivationPipeServer PipeServer);
