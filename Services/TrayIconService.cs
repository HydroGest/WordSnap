using Avalonia.Controls;

namespace WordSnap.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly TrayIcon? _trayIcon;

    public TrayIconService(MainWindow mainWindow, string iconPath)
    {
        if (!File.Exists(iconPath))
        {
            return;
        }

        using var stream = File.OpenRead(iconPath);
        _trayIcon = new TrayIcon
        {
            Icon = new WindowIcon(stream),
            ToolTipText = "WordSnap"
        };

        var menu = new NativeMenu();

        var openItem = new NativeMenuItem("打开");
        openItem.Click += (_, _) => mainWindow.ShowCapture();
        menu.Items.Add(openItem);

        var exitItem = new NativeMenuItem("退出");
        exitItem.Click += (_, _) => mainWindow.ExitApplication();
        menu.Items.Add(exitItem);

        _trayIcon.Menu = menu;
        _trayIcon.Clicked += (_, _) => mainWindow.ShowCapture();
    }

    public void Dispose()
    {
        _trayIcon?.Dispose();
    }
}
