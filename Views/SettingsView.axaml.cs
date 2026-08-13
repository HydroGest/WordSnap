using Avalonia.Controls;
using Avalonia.Interactivity;
using WordSnap.Services;

namespace WordSnap.Views;

public partial class SettingsView : UserControl
{
    private readonly SettingsStore _settings;

    public SettingsView(SettingsStore settings)
    {
        _settings = settings;
        InitializeComponent();
        LoadSettings();
    }

    private void LoadSettings()
    {
        var current = _settings.Current;
        BaseUrlBox.Text = current.BaseUrl;
        ApiKeyBox.Text = current.ApiKey;
        ModelBox.Text = current.Model;
        TimeoutBox.Value = current.TimeoutSeconds;
        ConcurrencyBox.Value = current.MaxConcurrency;
        AutoGenerateBox.IsChecked = current.AutoGenerate;
    }

    private void SaveButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var settings = new AppSettings
        {
            BaseUrl = BaseUrlBox.Text?.Trim() ?? string.Empty,
            ApiKey = ApiKeyBox.Text ?? string.Empty,
            Model = ModelBox.Text?.Trim() ?? string.Empty,
            TimeoutSeconds = Convert.ToInt32(TimeoutBox.Value ?? 60),
            MaxConcurrency = Convert.ToInt32(ConcurrencyBox.Value ?? 2),
            AutoGenerate = AutoGenerateBox.IsChecked == true
        };

        _settings.Save(settings);
        StatusText.Text = "设置已保存。";
    }
}
