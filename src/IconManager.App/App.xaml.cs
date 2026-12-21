using IconManager.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace IconManager.App;

public partial class App : Application
{
    private readonly StartupState _startup;
    private MainWindow? _window;

    /// <summary>Сервисы приложения (создаются один раз при запуске).</summary>
    public static AppServices? Services { get; private set; }

    /// <summary>Главное окно приложения.</summary>
    public static MainWindow? MainWindow { get; private set; }

    public App(StartupState startup)
    {
        _startup = startup;
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        AppServices services;
        try
        {
            services = new AppServices();
        }
        catch (Exception ex)
        {
            ShowFatalError(ex);
            return;
        }

        Services = services;

        var window = new MainWindow(services);
        _window = window;
        MainWindow = window;

        try
        {
            AppInstance.GetCurrent().Activated += OnInstanceActivated;
        }
        catch (Exception ex)
        {
            services.Logger.Warn($"Не удалось подписаться на активацию второго экземпляра: {ex.Message}");
        }

        _startup.Inbox.Changed += OnInboxChanged;

        window.Closed += (_, _) =>
        {
            try
            {
                AppInstance.GetCurrent().Activated -= OnInstanceActivated;
            }
            catch
            {
                // Игнорируем.
            }

            _startup.Inbox.Changed -= OnInboxChanged;
            try
            {
                _startup.PipeServer.Dispose();
            }
            catch
            {
                // Игнорируем.
            }

            try
            {
                services.SimpleIconsProvider.Dispose();
            }
            catch
            {
                // Игнорируем.
            }

            services.Logger.Info("Приложение закрыто.");
            MainWindow = null;
        };

        window.Activate();

        // Папки из командной строки этого запуска (контекстное меню).
        if (_startup.InitialFolders.Count > 0)
        {
            window.EnqueueFolders(_startup.InitialFolders);
        }

        PumpInbox();
        _ = services.InitializeAsync();
    }

    private void OnInstanceActivated(object? sender, AppActivationArguments args)
    {
        _window?.DispatcherQueue.TryEnqueue(() =>
        {
            PumpInbox();
            _window?.BringToFront();
        });
    }

    private void OnInboxChanged()
    {
        _window?.DispatcherQueue.TryEnqueue(PumpInbox);
    }

    private void PumpInbox()
    {
        var folders = _startup.Inbox.DrainFolders();
        if (folders.Count > 0)
        {
            _window?.EnqueueFolders(folders);
        }
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            Services?.Logger.Error($"Необработанное исключение: {e.Message}", e.Exception);
        }
        catch
        {
            // Игнорируем.
        }
    }

    private static void ShowFatalError(Exception ex)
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
            // Игнорируем.
        }

        var window = new Window { Title = "Icon Manager — ошибка запуска" };
        window.Content = new Microsoft.UI.Xaml.Controls.TextBlock
        {
            Text = "Не удалось запустить Icon Manager:\n\n" + ex.Message + "\n\nПодробности записаны в журнал в папке %LOCALAPPDATA%\\Icon Manager\\logs.",
            Margin = new Thickness(24),
            TextWrapping = TextWrapping.Wrap,
        };
        window.Activate();
    }
}
