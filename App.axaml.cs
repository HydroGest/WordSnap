using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WordSnap.Services;

namespace WordSnap;

public partial class App : Application
{
    private GlobalHotKeyService? _hotKey;
    private GenerationService? _generation;
    private TrayIconService? _trayIcon;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;

            var settings = new SettingsStore();
            var store = new WordBookStore();
            var llmClient = new LlmClient(settings);
            var generation = new GenerationService(store, llmClient, settings);
            var mainWindow = new MainWindow(store, generation, settings);

            desktop.MainWindow = mainWindow;
            _generation = generation;

            _hotKey = new GlobalHotKeyService();
            _hotKey.HotKeyPressed += mainWindow.ShowCapture;
            _hotKey.Start();

            _trayIcon = new TrayIconService(
                mainWindow,
                Path.Combine(AppContext.BaseDirectory, "Assets", "tray.png"));

            generation.Start();
            generation.EnqueuePending();

            desktop.Exit += (_, _) =>
            {
                _hotKey?.Dispose();
                _generation?.Dispose();
                _trayIcon?.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
