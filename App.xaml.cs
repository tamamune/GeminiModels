using System.Threading;
using System.Windows;
using System.Windows.Threading;
using GeminiQuotaWidget.Models;
using GeminiQuotaWidget.Services;
using GeminiQuotaWidget.Views;

namespace GeminiQuotaWidget;

/// <summary>
/// アプリケーション本体（システムトレイ常駐・単一起動制御・定期ポーリング・通知管理）
/// </summary>
public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "Local\\GeminiQuotaWidget_SingleInstance";

    private Mutex? _singleInstanceMutex;
    private SettingsService _settingsService = null!;
    private AppSettings _settings = null!;
    private AgyQuotaProvider _provider = null!;
    private BannerNotificationService _bannerService = null!;
    private TrayIconService _trayService = null!;
    private MainWidgetWindow _mainWindow = null!;

    private DispatcherTimer _pollTimer = null!;
    private DispatcherTimer _countdownTimer = null!;

    private QuotaSnapshot? _latestSnapshot;
    private bool _isFetching;

    // 同一リセット周期での重複通知防止用ステート
    private DateTime? _lastObservedResetTime;
    private double _lastObservedUsagePercent;
    private bool _notified80InCycle;
    private bool _notified95InCycle;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _settings = _settingsService.Load();
        _provider = new AgyQuotaProvider();
        _bannerService = new BannerNotificationService();

        _mainWindow = new MainWidgetWindow(_settings);
        _mainWindow.RefreshRequested += async (_, _) => await RefreshQuotaAsync(showBannerOnResult: false);
        _mainWindow.SettingsRequested += (_, _) => OpenSettingsWindow();
        _mainWindow.PinChanged += (_, isPinned) =>
        {
            _settings.IsPinned = isPinned;
            _settingsService.Save(_settings);
            _trayService.SyncMenuState(_settings.IsPinned, _settings.DemoMode, _settings.RunAtStartup, _settings.DisplayMode);
        };
        _mainWindow.SelectedGroupChanged += (_, groupName) =>
        {
            _settings.SelectedGroupName = groupName;
            _settingsService.Save(_settings);
            UpdateTrayFromLatest();
        };
        _mainWindow.DisplayModeChanged += (_, mode) =>
        {
            _settings.DisplayMode = mode;
            _settingsService.Save(_settings);
            _trayService.SyncMenuState(_settings.IsPinned, _settings.DemoMode, _settings.RunAtStartup, _settings.DisplayMode);
            UpdateTrayFromLatest();
        };
        _mainWindow.BoundsChanged += (_, _) => _settingsService.Save(_settings);

        _trayService = new TrayIconService();
        _trayService.SyncMenuState(_settings.IsPinned, _settings.DemoMode, _settings.RunAtStartup, _settings.DisplayMode);
        _trayService.ToggleWindowRequested += (_, _) => ToggleMainWindow();
        _trayService.RefreshRequested += async (_, _) => await RefreshQuotaAsync(showBannerOnResult: false);
        _trayService.SettingsRequested += (_, _) => OpenSettingsWindow();
        _trayService.OpenTaskbarSettingsRequested += (_, _) => OpenTaskbarSettings();
        _trayService.DisplayModeSelected += (_, mode) =>
        {
            _settings.DisplayMode = mode;
            _settingsService.Save(_settings);
            _mainWindow.ApplyAppearance(_settings);
            _trayService.SyncMenuState(_settings.IsPinned, _settings.DemoMode, _settings.RunAtStartup, _settings.DisplayMode);
            UpdateTrayFromLatest();
        };
        _trayService.PinToggled += (_, isPinned) =>
        {
            _settings.IsPinned = isPinned;
            _settingsService.Save(_settings);
            _mainWindow.ApplyAppearance(_settings);
            if (isPinned && !_mainWindow.IsVisible)
            {
                _mainWindow.ShowAtPreferredPosition();
            }
        };
        _trayService.DemoToggled += async (_, isDemo) =>
        {
            _settings.DemoMode = isDemo;
            _settingsService.Save(_settings);
            await RefreshQuotaAsync(showBannerOnResult: false);
        };
        _trayService.StartupToggled += (_, runAtStartup) =>
        {
            _settings.RunAtStartup = runAtStartup;
            _settingsService.Save(_settings);
        };
        _trayService.ExitRequested += (_, _) => ExitApplication();

        // 1秒ごとのカウントダウン更新
        _countdownTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _countdownTimer.Tick += (_, _) =>
        {
            _mainWindow.UpdateCountdownTick();
            UpdateTrayFromLatest();
        };
        _countdownTimer.Start();

        // 定期ポーリングタイマー
        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(Math.Max(1, _settings.RefreshIntervalMinutes))
        };
        _pollTimer.Tick += async (_, _) => await RefreshQuotaAsync(showBannerOnResult: false);
        _pollTimer.Start();

        // 初回取得と画面表示
        await RefreshQuotaAsync(showBannerOnResult: false);
        _mainWindow.ShowAtPreferredPosition();
    }

    private void ToggleMainWindow()
    {
        if (_mainWindow.IsVisible)
        {
            _mainWindow.Hide();
        }
        else
        {
            _mainWindow.ShowAtPreferredPosition();
        }
    }

    private void OpenSettingsWindow()
    {
        var wasVisible = _mainWindow.IsVisible;
        var settingsWindow = new SettingsWindow(_settings, _provider, _bannerService);
        if (wasVisible)
        {
            settingsWindow.Owner = _mainWindow;
        }

        if (settingsWindow.ShowDialog() == true)
        {
            _settings = settingsWindow.ResultSettings;
            _settingsService.Save(_settings);
            _mainWindow.ApplyAppearance(_settings);
            _trayService.SyncMenuState(_settings.IsPinned, _settings.DemoMode, _settings.RunAtStartup, _settings.DisplayMode);
            _pollTimer.Interval = TimeSpan.FromMinutes(Math.Max(1, _settings.RefreshIntervalMinutes));
            _ = RefreshQuotaAsync(showBannerOnResult: false);
        }
    }

    private static void OpenTaskbarSettings()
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

    private async Task RefreshQuotaAsync(bool showBannerOnResult)
    {
        if (_isFetching)
        {
            return;
        }

        _isFetching = true;
        try
        {
            var snapshot = await _provider.FetchAsync(_settings);
            _latestSnapshot = snapshot;

            _mainWindow.UpdateSnapshot(snapshot);
            UpdateTrayFromLatest();
            EvaluateNotifications(snapshot);

            if (showBannerOnResult)
            {
                _bannerService.ShowInfo("クォータ更新完了", snapshot.IsLive ? "最新データを取得しました。" : "デモデータを更新しました。");
            }
        }
        finally
        {
            _isFetching = false;
        }
    }

    private QuotaGroupSnapshot? GetActiveGroup()
    {
        if (_latestSnapshot is null || _latestSnapshot.Groups.Count == 0)
        {
            return null;
        }

        return _latestSnapshot.Groups.FirstOrDefault(g =>
                   string.Equals(g.GroupName, _settings.SelectedGroupName, StringComparison.OrdinalIgnoreCase))
               ?? _latestSnapshot.Groups[0];
    }

    private void UpdateTrayFromLatest()
    {
        var isWeeklyMode = string.Equals(_settings.DisplayMode, "Weekly", StringComparison.OrdinalIgnoreCase);
        var group = GetActiveGroup();
        if (group is null)
        {
            _trayService.UpdateIcon(0, "Gemini クォータ監視", isWeeklyMode);
            return;
        }

        var rem = group.GetFiveHourRemaining(DateTime.Now);
        var modeTag = _latestSnapshot?.IsLive == true ? "LIVE" : "DEMO";
        var fiveHourPct = Math.Round(group.FiveHourUsagePercent);
        var weeklyPct = group.HasWeeklyBucket ? $"{Math.Round(group.WeeklyUsagePercent):0}%" : "--%";
        var iconPercent = isWeeklyMode && group.HasWeeklyBucket
            ? group.WeeklyUsagePercent
            : group.FiveHourUsagePercent;
        var tooltip = $"Gemini[{modeTag}] 5h:{fiveHourPct:0}% 週:{weeklyPct} (残り{(int)Math.Floor(rem.TotalHours)}:{rem.Minutes:00})";
        _trayService.UpdateIcon(iconPercent, tooltip, isWeeklyMode);
    }

    private void EvaluateNotifications(QuotaSnapshot snapshot)
    {
        // デモ表示中は実通知の誤報を避ける
        if (!snapshot.IsLive)
        {
            return;
        }

        var group = GetActiveGroup();
        if (group is null)
        {
            return;
        }

        // リセット検知
        if (_lastObservedResetTime.HasValue)
        {
            var resetAdvanced = (group.FiveHourResetTime - _lastObservedResetTime.Value).TotalMinutes > 10;
            var usageDropped = _lastObservedUsagePercent - group.FiveHourUsagePercent >= 25.0;

            if (resetAdvanced || usageDropped)
            {
                _notified80InCycle = false;
                _notified95InCycle = false;

                if (_settings.NotifyOnReset)
                {
                    _bannerService.ShowInfo(
                        "Gemini 5時間枠がリセットされました",
                        $"現在の使用率: {Math.Round(group.FiveHourUsagePercent):0}%（次回リセット {group.FiveHourResetTime:MM/dd HH:mm}）");
                }
            }
        }

        _lastObservedResetTime = group.FiveHourResetTime;
        _lastObservedUsagePercent = group.FiveHourUsagePercent;

        if (_settings.NotifyAt95Percent && group.FiveHourUsagePercent >= 95.0 && !_notified95InCycle)
        {
            _notified95InCycle = true;
            _notified80InCycle = true;
            _bannerService.ShowDanger(
                "Gemini 利用枠が上限間近 (95%)",
                $"5時間枠の使用率が {Math.Round(group.FiveHourUsagePercent):0}% に達しました。リセット予定: {group.FiveHourResetTime:HH:mm}");
        }
        else if (_settings.NotifyAt80Percent && group.FiveHourUsagePercent >= 80.0 && !_notified80InCycle)
        {
            _notified80InCycle = true;
            _bannerService.ShowWarning(
                "Gemini 利用枠アラート (80%)",
                $"5時間枠の使用率が {Math.Round(group.FiveHourUsagePercent):0}% に達しました。リセット予定: {group.FiveHourResetTime:HH:mm}");
        }
    }

    private void ExitApplication()
    {
        _pollTimer.Stop();
        _countdownTimer.Stop();
        _trayService.Dispose();
        _mainWindow.ForceClose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayService?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
