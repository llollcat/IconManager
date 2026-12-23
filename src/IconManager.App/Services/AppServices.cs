using IconManager.App.ViewModels;
using IconManager.Core.Services;
using IconManager.SimpleIcons;
using IconManager.Windows;

namespace IconManager.App.Services;

/// <summary>Все сервисы приложения, создаются один раз при запуске в UI-потоке.</summary>
public sealed class AppServices
{
    private SuggestionEngine _engine;

    public AppPaths Paths { get; }

    public Logger Logger { get; }

    public SettingsService Settings { get; }

    public LibraryService Library { get; }

    public SimpleIconsProvider SimpleIconsProvider { get; }

    public CatalogService Catalog { get; }

    public FolderIconService FolderIcons { get; }

    public ContextMenuService ContextMenu { get; }

    public SuggestionViewModel Suggestions { get; }

    public LibraryViewModel LibraryVm { get; }

    public string ExePath { get; }

    /// <summary>Путь, из которого библиотека была перенесена в текущем сеансе (для инструмента починки).</summary>
    public string? LastLibraryMoveFrom { get; set; }

    /// <summary>Движок подбора; пересоздаётся в фоне после обновления индекса Simple Icons.</summary>
    public SuggestionEngine Engine => Volatile.Read(ref _engine);

    public AppServices()
    {
        Paths = AppPaths.Default;
        Logger = new Logger(Path.Combine(Paths.LogsDirectory, "app.log"));
        ExePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "IconManager.exe");
        Logger.Info($"Запуск Icon Manager (pid {Environment.ProcessId}). Exe: {ExePath}");

        Settings = new SettingsService(Paths.RootDirectory);
        Settings.Load();

        FolderIcons = new FolderIconService(Logger);
        ContextMenu = new ContextMenuService(logger: Logger);
        Library = new LibraryService(Settings.Current.LibraryPath, Logger);
        SimpleIconsProvider = new SimpleIconsProvider(Paths, Logger);
        Catalog = new CatalogService(SimpleIconsProvider, Library, Settings, Logger);
        Catalog.InitializeFromCache();

        _engine = new SuggestionEngine(Catalog.AllIcons);
        Catalog.CatalogChanged += OnCatalogChanged;

        Suggestions = new SuggestionViewModel(this);
        LibraryVm = new LibraryViewModel(this);
    }

    private void OnCatalogChanged()
    {
        var icons = Catalog.AllIcons;
        _ = Task.Run(() =>
        {
            try
            {
                var engine = new SuggestionEngine(icons);
                Volatile.Write(ref _engine, engine);
                Logger.Info($"Движок подбора перестроен: {engine.Icons.Count} иконок.");
            }
            catch (Exception ex)
            {
                Logger.Error("Не удалось перестроить движок подбора", ex);
            }
        });
    }

    /// <summary>Инициализация после показа окна: библиотека, контекстное меню, кэш каталога, автосинхронизация индекса.</summary>
    public async Task InitializeAsync()
    {
        try
        {
            Library.EnsureCreated();
        }
        catch (Exception ex)
        {
            Logger.Error("Не удалось создать папку библиотеки", ex);
        }

        // Материализуем встроенный набор в Documents\Icon Manager\default: файлы .ico и index.json.
        try
        {
            var createdDefaults = await DefaultIconsService.EnsureInstalledAsync(Library, Logger);
            if (createdDefaults > 0)
            {
                Logger.Info($"Иконки по умолчанию созданы в папке default: {createdDefaults}.");
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"Не удалось подготовить иконки по умолчанию: {ex.Message}");
        }

        SyncContextMenuOnStartup();

        try
        {
            await LibraryVm.InitializeAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("Ошибка инициализации библиотеки иконок", ex);
        }

        var syncedAt = Settings.Current.SimpleIconsIndexSyncedAt;
        var needSync = syncedAt is null
            || DateTimeOffset.Now - syncedAt.Value > TimeSpan.FromDays(7)
            || !Catalog.HasSimpleIcons;

        if (needSync)
        {
            try
            {
                var count = await Catalog.SyncSimpleIconsAsync();
                Logger.Info($"Автоматическая синхронизация индекса Simple Icons: {count} иконок.");
            }
            catch (Exception ex)
            {
                Logger.Warn($"Автоматическая синхронизация индекса Simple Icons не удалась: {ex.Message}");
            }
        }
    }

    private void SyncContextMenuOnStartup()
    {
        try
        {
            if (Settings.Current.ContextMenuEnabled)
            {
                if (!ContextMenu.IsRegistered(ExePath))
                {
                    ContextMenu.Register(ExePath);
                }
            }
            else
            {
                // Всегда вызываем Unregister: он также убирает старый ключ Folder\shell, если тот остался.
                ContextMenu.Unregister();
            }
        }
        catch (Exception ex)
        {
            Logger.Error("Не удалось синхронизировать пункт контекстного меню при запуске", ex);
        }
    }
}
