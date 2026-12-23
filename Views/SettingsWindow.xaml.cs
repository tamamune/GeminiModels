using System.Windows;
using GeminiQuotaWidget.Models;
using GeminiQuotaWidget.Services;

namespace GeminiQuotaWidget.Views;

/// <summary>
/// ダークテーマの設定ウィンドウ
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppSettings _workingCopy;
    private readonly AgyQuotaProvider _provider;
    private readonly BannerNotificationService _bannerService;

    public SettingsWindow(AppSettings currentSettings, AgyQuotaProvider provider, BannerNotificationService bannerService)
    {
        InitializeComponent();
        _provider = provider;
        _bannerService = bannerService;

        // キャンセル時に元設定を汚さないようコピーを編集
        _workingCopy = new AppSettings
        {
            IsPinned = currentSettings.IsPinned,
            WindowLeft = currentSettings.WindowLeft,
            WindowTop = currentSettings.WindowTop,
            WindowWidth = currentSettings.WindowWidth,
            WindowHeight = currentSettings.WindowHeight,
            Opacity = currentSettings.Opacity,
            AlwaysOnTopWhenPinned = currentSettings.AlwaysOnTopWhenPinned,
            RefreshIntervalMinutes = currentSettings.RefreshIntervalMinutes,
            CustomAgyPath = currentSettings.CustomAgyPath,
            DemoMode = currentSettings.DemoMode,
            DemoFiveHourUsagePercent = currentSettings.DemoFiveHourUsagePercent,
            DemoWeeklyRemainingPercent = currentSettings.DemoWeeklyRemainingPercent,
            DisplayMode = currentSettings.DisplayMode,
            SelectedGroupName = currentSettings.SelectedGroupName,
            NotifyAt80Percent = currentSettings.NotifyAt80Percent,
            NotifyAt95Percent = currentSettings.NotifyAt95Percent,
            NotifyOnReset = currentSettings.NotifyOnReset,
            RunAtStartup = currentSettings.RunAtStartup
        };

        DemoModeCheckBox.IsChecked = _workingCopy.DemoMode;
        if (string.Equals(_workingCopy.DisplayMode, "Weekly", StringComparison.OrdinalIgnoreCase))
        {
            WeeklyModeRadio.IsChecked = true;
        }
        else
        {
            FiveHourModeRadio.IsChecked = true;
        }
        AgyPathTextBox.Text = _workingCopy.CustomAgyPath;
        DemoFiveHourSlider.Value = _workingCopy.DemoFiveHourUsagePercent;
        DemoWeeklySlider.Value = _workingCopy.DemoWeeklyRemainingPercent;
        IntervalSlider.Value = _workingCopy.RefreshIntervalMinutes;
        OpacitySlider.Value = Math.Round(_workingCopy.Opacity * 100);
        AlwaysOnTopCheckBox.IsChecked = _workingCopy.AlwaysOnTopWhenPinned;
        StartupCheckBox.IsChecked = _workingCopy.RunAtStartup;
        Notify80CheckBox.IsChecked = _workingCopy.NotifyAt80Percent;
        Notify95CheckBox.IsChecked = _workingCopy.NotifyAt95Percent;
        NotifyResetCheckBox.IsChecked = _workingCopy.NotifyOnReset;

        UpdateSliderLabels();
        UpdateDemoPanelState();

        var detected = _provider.FindAgyExecutable(_workingCopy.CustomAgyPath);
        ConnectionStatusText.Text = detected is not null
            ? $"検出済み: {detected}"
            : "agy.exe は現在未検出です（インストール後に「接続テスト」で確認できます）。";
    }

    public AppSettings ResultSettings => _workingCopy;

    private void DemoModeCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        UpdateDemoPanelState();
    }

    private void UpdateDemoPanelState()
    {
        if (DemoValuesPanel is not null)
        {
            DemoValuesPanel.IsEnabled = DemoModeCheckBox.IsChecked == true;
            DemoValuesPanel.Opacity = DemoValuesPanel.IsEnabled ? 1.0 : 0.45;
        }
    }

    private void DemoSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateSliderLabels();
    }

    private void IntervalSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateSliderLabels();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateSliderLabels();
    }

    private void UpdateSliderLabels()
    {
        if (DemoFiveHourValueText is not null)
            DemoFiveHourValueText.Text = $"{Math.Round(DemoFiveHourSlider.Value):0}%";
        if (DemoWeeklyValueText is not null)
            DemoWeeklyValueText.Text = $"{Math.Round(DemoWeeklySlider.Value):0}%";
        if (IntervalValueText is not null)
            IntervalValueText.Text = $"{Math.Round(IntervalSlider.Value):0}分";
        if (OpacityValueText is not null)
            OpacityValueText.Text = $"{Math.Round(OpacitySlider.Value):0}%";
    }

    private void BrowseAgyButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "agy 実行ファイルを選択",
            Filter = "実行ファイル (*.exe;*.cmd)|*.exe;*.cmd|すべてのファイル (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true)
        {
            AgyPathTextBox.Text = dialog.FileName;
        }
    }

    private async void TestConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        ConnectionStatusText.Text = "接続テスト中...";
        ConnectionStatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0xE1, 0x5A));

        var (ok, message) = await _provider.TestConnectionAsync(AgyPathTextBox.Text.Trim());
        ConnectionStatusText.Text = message;
        ConnectionStatusText.Foreground = ok
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1C, 0xEA, 0xD8))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x9C, 0x9C));
    }

    private void TestBannerButton_Click(object sender, RoutedEventArgs e)
    {
        _bannerService.ShowInfo(
            "Gemini クォータ通知テスト",
            "独自カスタムGUIバナー通知は正常に動作しています（5時間枠 使用率 34%）。");
    }

    private void OpenTaskbarSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:taskbar")
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // 設定画面起動に失敗してもアプリ本体は継続する
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        _workingCopy.DemoMode = DemoModeCheckBox.IsChecked == true;
        _workingCopy.DisplayMode = WeeklyModeRadio.IsChecked == true ? "Weekly" : "FiveHour";
        _workingCopy.CustomAgyPath = AgyPathTextBox.Text.Trim();
        _workingCopy.DemoFiveHourUsagePercent = Math.Round(DemoFiveHourSlider.Value);
        _workingCopy.DemoWeeklyRemainingPercent = Math.Round(DemoWeeklySlider.Value);
        _workingCopy.RefreshIntervalMinutes = (int)Math.Round(IntervalSlider.Value);
        _workingCopy.Opacity = Math.Round(OpacitySlider.Value) / 100.0;
        _workingCopy.AlwaysOnTopWhenPinned = AlwaysOnTopCheckBox.IsChecked == true;
        _workingCopy.RunAtStartup = StartupCheckBox.IsChecked == true;
        _workingCopy.NotifyAt80Percent = Notify80CheckBox.IsChecked == true;
        _workingCopy.NotifyAt95Percent = Notify95CheckBox.IsChecked == true;
        _workingCopy.NotifyOnReset = NotifyResetCheckBox.IsChecked == true;

        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
