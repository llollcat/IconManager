using System.Runtime.InteropServices;
using IconManager.App.Services;
using IconManager.App.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using WinRT.Interop;

namespace IconManager.App;

public sealed partial class MainWindow : Window
{
    private const int SwShow = 5;

    private readonly AppServices _services;
    private readonly SuggestionPage _suggestionPage;
    private readonly LibraryPage _libraryPage;
    private readonly SettingsPage _settingsPage;
    private readonly ActivationCoordinator _activation;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarDragRegion);

        _suggestionPage = new SuggestionPage(services);
        _libraryPage = new LibraryPage(services);
        _settingsPage = new SettingsPage(services);

        _activation = new ActivationCoordinator(DispatcherQueue);
        _activation.FoldersReady += OnFoldersReady;

        RootGrid.ActualThemeChanged += (_, _) => UpdateTitleBarColors();
        UpdateTitleBarColors();
        ConfigureWindow();

        ShowPage(SuggestItem);
        Nav.SelectedItem = SuggestItem;
    }

    /// <summary>Добавляет папки в очередь активации (объединяет быстрые запуски в одну пачку).</summary>
    public void EnqueueFolders(IReadOnlyList<string> folders) => _activation.Enqueue(folders);

    /// <summary>Выводит окно на передний план.</summary>
    public void BringToFront()
    {
        try
        {
            if (AppWindow.Presenter is OverlappedPresenter presenter && presenter.State == OverlappedPresenterState.Minimized)
            {
                presenter.Restore();
            }

            Activate();
            var hwnd = WindowNative.GetWindowHandle(this);
            ShowWindow(hwnd, SwShow);
            SetForegroundWindow(hwnd);
        }
        catch
        {
            // Игнорируем ошибки активации окна.
        }
    }

    private void ConfigureWindow()
    {
        try
        {
            Title = "Icon Manager";
            var appWindow = AppWindow;
            appWindow.Title = "Icon Manager";

            var hwnd = WindowNative.GetWindowHandle(this);
            var dpi = GetDpiForWindow(hwnd);
            var scale = dpi > 0 ? dpi / 96.0 : 1.0;

            var display = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
            var work = display.WorkArea;
            var width = Math.Min((int)Math.Round(1210 * scale), work.Width);
            var height = Math.Min((int)Math.Round(820 * scale), work.Height);
            var x = work.X + Math.Max(0, (work.Width - width) / 2);
            var y = work.Y + Math.Max(0, (work.Height - height) / 2);
            appWindow.MoveAndResize(new RectInt32(x, y, width, height));
        }
        catch (Exception ex)
        {
            _services.Logger.Warn($"Не удалось настроить размер окна: {ex.Message}");
        }
    }

    private void UpdateTitleBarColors()
    {
        try
        {
            var titleBar = AppWindow.TitleBar;
            var dark = RootGrid.ActualTheme == ElementTheme.Dark;
            var foreground = dark ? global::Windows.UI.Color.FromArgb(255, 255, 255, 255) : global::Windows.UI.Color.FromArgb(255, 0, 0, 0);
            var inactiveForeground = dark ? global::Windows.UI.Color.FromArgb(255, 160, 160, 160) : global::Windows.UI.Color.FromArgb(255, 110, 110, 110);

            titleBar.ButtonBackgroundColor = Colors.Transparent;
            titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            titleBar.ButtonForegroundColor = foreground;
            titleBar.ButtonHoverForegroundColor = foreground;
            titleBar.ButtonPressedForegroundColor = foreground;
            titleBar.ButtonInactiveForegroundColor = inactiveForeground;
            titleBar.ButtonHoverBackgroundColor = dark ? global::Windows.UI.Color.FromArgb(255, 60, 60, 60) : global::Windows.UI.Color.FromArgb(255, 228, 228, 228);
            titleBar.ButtonPressedBackgroundColor = dark ? global::Windows.UI.Color.FromArgb(255, 82, 82, 82) : global::Windows.UI.Color.FromArgb(255, 208, 208, 208);
        }
        catch
        {
            // Настройка цветов кнопок окна не критична.
        }
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item)
        {
            ShowPage(item);
        }
    }

    private void ShowPage(NavigationViewItem item)
    {
        var tag = item.Tag as string;
        FrameworkElement page = tag switch
        {
            "library" => _libraryPage,
            "settings" => _settingsPage,
            _ => _suggestionPage,
        };

        if (PageHost.Children.Count != 1 || !ReferenceEquals(PageHost.Children[0], page))
        {
            PageHost.Children.Clear();
            PageHost.Children.Add(page);
        }

        if (tag == "library")
        {
            _libraryPage.OnNavigatedTo();
        }
        else if (tag == "settings")
        {
            _settingsPage.OnNavigatedTo();
        }
    }

    private async void OnFoldersReady(IReadOnlyList<string> folders)
    {
        try
        {
            ShowPage(SuggestItem);
            if (!ReferenceEquals(Nav.SelectedItem, SuggestItem))
            {
                Nav.SelectedItem = SuggestItem;
            }

            await _suggestionPage.AddFoldersAsync(folders);
        }
        catch (Exception ex)
        {
            _services.Logger.Error("Не удалось обработать папки, полученные из контекстного меню", ex);
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hwnd, int nCmdShow);
}
