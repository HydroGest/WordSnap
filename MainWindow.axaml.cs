using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using WordSnap.Services;
using WordSnap.Views;

namespace WordSnap;

public partial class MainWindow : Window
{
    private readonly CaptureView _capture;
    private readonly LibraryView _library;
    private readonly SettingsView _settings;
    private bool _allowClose;

    public MainWindow(
        WordBookStore store,
        GenerationService generation,
        SettingsStore settings)
    {
        InitializeComponent();
        _capture = new CaptureView(store, generation);
        _library = new LibraryView(store, generation);
        _settings = new SettingsView(settings);
        PageHost.Content = _capture;
    }

    public void ShowCapture()
    {
        PageHost.Content = _capture;
        SetActiveNav(CaptureNavButton);
        if (!IsVisible)
        {
            Show();
        }

        WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        _capture.FocusSentenceBox();
    }

    public void ShowLibrary()
    {
        PageHost.Content = _library;
        SetActiveNav(LibraryNavButton);
        _library.Refresh();
    }

    public void ShowSettings()
    {
        PageHost.Content = _settings;
        SetActiveNav(SettingsNavButton);
    }

    public void ExitApplication()
    {
        _allowClose = true;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            lifetime.TryShutdown();
        }
        else
        {
            Close();
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    private void CaptureNavButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ShowCapture();
    }

    private void LibraryNavButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ShowLibrary();
    }

    private void SettingsNavButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ShowSettings();
    }

    private void SetActiveNav(Button active)
    {
        CaptureNavButton.Classes.Remove("active");
        LibraryNavButton.Classes.Remove("active");
        SettingsNavButton.Classes.Remove("active");
        active.Classes.Add("active");
    }
}
