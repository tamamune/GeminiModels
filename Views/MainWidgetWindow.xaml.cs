using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GeminiQuotaWidget.Models;

namespace GeminiQuotaWidget.Views;

/// <summary>
/// メインのクォータ監視ウィジェットウィンドウ
/// </summary>
public partial class MainWidgetWindow : Window
{
    private AppSettings _settings;
    private QuotaSnapshot? _currentSnapshot;
    private QuotaGroupSnapshot? _activeGroup;

    private bool _isResizing;
    private System.Windows.Point _resizeStartScreenPoint;
    private double _resizeStartWidth;
    private double _resizeStartHeight;

    private DateTime _lastShownUtc = DateTime.MinValue;
    private bool _suppressGroupSelection;
    private bool _allowClose;

    public event EventHandler? RefreshRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler<bool>? PinChanged;
    public event EventHandler<string>? SelectedGroupChanged;
    public event EventHandler<string>? DisplayModeChanged;
    public event EventHandler? BoundsChanged;

    public MainWidgetWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        Width = _settings.WindowWidth;
        Height = _settings.WindowHeight;
        ApplyAppearance(_settings);
    }

    /// <summary>
    /// アプリ終了時にのみ実際に Close() を許可する
    /// </summary>
    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    /// <summary>
    /// 設定値（透過度・ピン留め・最前面）を反映する
    /// </summary>
    public void ApplyAppearance(AppSettings settings)
    {
        _settings = settings;
        CardBorder.Opacity = Math.Clamp(settings.Opacity, 0.4, 1.0);
        Topmost = !settings.IsPinned || settings.AlwaysOnTopWhenPinned;

        // ピン留め状態に応じたアイコン色
        PinIconPath.Fill = settings.IsPinned
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x00, 0xE8, 0xD5))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB9, 0xCE, 0xE6));
        PinButton.ToolTip = settings.IsPinned
            ? "ピン留め中（クリックでポップアップモードへ）"
            : "ピン留め（常時表示）を切替";

        UpdateModeButtons();
        UpdateCountdownTick();
    }

    private void UpdateModeButtons()
    {
        var isWeekly = string.Equals(_settings.DisplayMode, "Weekly", StringComparison.OrdinalIgnoreCase);

        FiveHourModeButton.Background = !isWeekly
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2A, 0x5A, 0x86))
            : System.Windows.Media.Brushes.Transparent;
        FiveHourModeButton.Foreground = !isWeekly
            ? System.Windows.Media.Brushes.White
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x8F, 0xB2, 0xD9));

        WeeklyModeButton.Background = isWeekly
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x7A, 0x62, 0x1E))
            : System.Windows.Media.Brushes.Transparent;
        WeeklyModeButton.Foreground = isWeekly
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0xE8, 0x66))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x8F, 0xB2, 0xD9));
    }

    private void FiveHourModeButton_Click(object sender, RoutedEventArgs e)
    {
        SetDisplayMode("FiveHour");
    }

    private void WeeklyModeButton_Click(object sender, RoutedEventArgs e)
    {
        SetDisplayMode("Weekly");
    }

    private void SetDisplayMode(string mode)
    {
        var normalized = string.Equals(mode, "Weekly", StringComparison.OrdinalIgnoreCase) ? "Weekly" : "FiveHour";
        if (string.Equals(_settings.DisplayMode, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _settings.DisplayMode = normalized;
        UpdateModeButtons();
        UpdateCountdownTick();
        DisplayModeChanged?.Invoke(this, normalized);
    }

    /// <summary>
    /// クォータスナップショットを画面に反映する
    /// </summary>
    public void UpdateSnapshot(QuotaSnapshot snapshot)
    {
        _currentSnapshot = snapshot;

        // ステータスバッジ
        if (snapshot.IsLive)
        {
            StatusBadge.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x33, 0x00, 0xE8, 0xD5));
            StatusBadge.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x88, 0x00, 0xE8, 0xD5));
            StatusBadgeText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5B, 0xFF, 0xF0));
            StatusBadgeText.Text = "LIVE";
        }
        else
        {
            StatusBadge.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x38, 0xFF, 0xB7, 0x4D));
            StatusBadge.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x77, 0xFF, 0xB7, 0x4D));
            StatusBadgeText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0xD0, 0x7F));
            StatusBadgeText.Text = "DEMO";
        }

        // 複数モデルグループがある場合は切替コンボを表示
        _suppressGroupSelection = true;
        try
        {
            if (snapshot.Groups.Count > 1)
            {
                GroupComboBox.ItemsSource = snapshot.Groups.Select(g => g.GroupName).ToList();
                GroupComboBox.Visibility = Visibility.Visible;

                var match = snapshot.Groups.FirstOrDefault(g =>
                    string.Equals(g.GroupName, _settings.SelectedGroupName, StringComparison.OrdinalIgnoreCase));
                _activeGroup = match ?? snapshot.Groups[0];
                GroupComboBox.SelectedItem = _activeGroup.GroupName;
            }
            else
            {
                GroupComboBox.Visibility = Visibility.Collapsed;
                _activeGroup = snapshot.Groups.FirstOrDefault();
            }
        }
        finally
        {
            _suppressGroupSelection = false;
        }

        // ヒント行（未接続やエラー時のみ表示）
        if (!snapshot.IsLive && !string.IsNullOrWhiteSpace(snapshot.StatusMessage) && !_settings.DemoMode)
        {
            HintTextBlock.Text = snapshot.StatusMessage;
            HintTextBlock.Visibility = Visibility.Visible;
        }
        else
        {
            HintTextBlock.Visibility = Visibility.Collapsed;
        }

        UpdateCountdownTick();
    }

    /// <summary>
    /// 現在時刻に基づいて残り時間とゲージ表示を更新する（1秒タイマーから呼び出し）
    /// </summary>
    public void UpdateCountdownTick()
    {
        if (_activeGroup is null)
        {
            return;
        }

        var now = DateTime.Now;
        var fiveHourRemaining = _activeGroup.GetFiveHourRemaining(now);
        var totalHours = (int)Math.Floor(fiveHourRemaining.TotalHours);
        var fiveHourRemFraction = _activeGroup.GetFiveHourRemainingFraction(now);
        var fiveHourUsagePct = Math.Clamp(_activeGroup.FiveHourUsagePercent, 0.0, 100.0);
        var fiveHourUsageColor = fiveHourUsagePct >= 95.0
            ? System.Windows.Media.Color.FromRgb(0xFF, 0x5A, 0x6E)
            : fiveHourUsagePct >= 80.0
                ? System.Windows.Media.Color.FromRgb(0xFF, 0xE1, 0x5A)
                : System.Windows.Media.Color.FromRgb(0x00, 0xE8, 0xD5);

        var isWeeklyMode = string.Equals(_settings.DisplayMode, "Weekly", StringComparison.OrdinalIgnoreCase);

        if (isWeeklyMode)
        {
            // 週間枠モード: 左=5時間枠の使用量, 右=週間枠の使用量, 下=5時間枠の残り時間
            TimeRingGauge.ValueText = $"{Math.Round(fiveHourUsagePct):0}%";
            TimeRingGauge.LabelText = "5H USAGE";
            TimeRingGauge.Progress = fiveHourUsagePct / 100.0;
            TimeRingGauge.ArcBrush = new SolidColorBrush(fiveHourUsageColor);
            TimeRingGauge.LabelBrush = new SolidColorBrush(fiveHourUsageColor);
            TimeRingGauge.ShowOuterDashedRing = false;

            if (_activeGroup.HasWeeklyBucket)
            {
                var weeklyUsagePct = Math.Clamp(_activeGroup.WeeklyUsagePercent, 0.0, 100.0);
                var weeklyColor = weeklyUsagePct >= 95.0
                    ? System.Windows.Media.Color.FromRgb(0xFF, 0x5A, 0x6E)
                    : weeklyUsagePct >= 80.0
                        ? System.Windows.Media.Color.FromRgb(0xFF, 0xA7, 0x26)
                        : System.Windows.Media.Color.FromRgb(0xFF, 0xE8, 0x66);

                UsageRingGauge.ValueText = $"{Math.Round(weeklyUsagePct):0}%";
                UsageRingGauge.LabelText = "WEEKLY";
                UsageRingGauge.Progress = weeklyUsagePct / 100.0;
                UsageRingGauge.ArcBrush = new SolidColorBrush(weeklyColor);
                UsageRingGauge.LabelBrush = new SolidColorBrush(weeklyColor);
                UsageRingGauge.ShowOuterDashedRing = false;

                var weeklyRem = _activeGroup.GetWeeklyRemaining(now);
                FiveHourResetTextBlock.Text = $"週間リセット  {_activeGroup.WeeklyResetTime:MM/dd HH:mm}";
                PaceStatusTextBlock.Text = $"あと {weeklyRem.Days}日 {weeklyRem.Hours}時間 {weeklyRem.Minutes}分";
            }
            else
            {
                UsageRingGauge.ValueText = "--%";
                UsageRingGauge.LabelText = "WEEKLY";
                UsageRingGauge.Progress = 0.0;
                UsageRingGauge.ArcBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x86, 0xA3));
                UsageRingGauge.LabelBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x8F, 0xB2, 0xD9));
                UsageRingGauge.ShowOuterDashedRing = false;

                FiveHourResetTextBlock.Text = "週間枠データなし";
                PaceStatusTextBlock.Text = _activeGroup.GetPaceStatusText(now);
            }

            BottomSectionTitleTextBlock.Text = "5時間枠の残り時間";
            WeeklyPercentTextBlock.Text = $"{totalHours}:{fiveHourRemaining.Minutes:00}";
            WeeklyPercentTextBlock.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x5C, 0xB8));
            WeeklyBarFill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x2E, 0x9F));
            UpdateWeeklyBarWidth(fiveHourRemFraction * 100.0);
            WeeklyResetTextBlock.Text = $"5時間枠リセット  {_activeGroup.FiveHourResetTime:MM/dd HH:mm}";
        }
        else
        {
            // 5時間枠モード: 左=残り時間, 右=使用量, 下=週間の残量
            TimeRingGauge.ValueText = $"{totalHours}:{fiveHourRemaining.Minutes:00}";
            TimeRingGauge.LabelText = "TIME";
            TimeRingGauge.Progress = fiveHourRemFraction;
            TimeRingGauge.ArcBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x2E, 0x9F));
            TimeRingGauge.LabelBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x3B, 0x9A));
            TimeRingGauge.ShowOuterDashedRing = true;

            UsageRingGauge.ValueText = $"{Math.Round(fiveHourUsagePct):0}%";
            UsageRingGauge.LabelText = "USAGE";
            UsageRingGauge.Progress = fiveHourUsagePct / 100.0;
            UsageRingGauge.ArcBrush = new SolidColorBrush(fiveHourUsageColor);
            UsageRingGauge.LabelBrush = new SolidColorBrush(fiveHourUsageColor);
            UsageRingGauge.ShowOuterDashedRing = false;

            FiveHourResetTextBlock.Text = $"リセット  {_activeGroup.FiveHourResetTime:MM/dd HH:mm}";
            PaceStatusTextBlock.Text = _activeGroup.GetPaceStatusText(now);

            BottomSectionTitleTextBlock.Text = "週間の残量";
            WeeklyPercentTextBlock.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0xE8, 0x66));
            WeeklyBarFill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0xE8, 0x66));

            if (_activeGroup.HasWeeklyBucket)
            {
                var weeklyPct = Math.Clamp(_activeGroup.WeeklyRemainingPercent, 0.0, 100.0);
                WeeklyPercentTextBlock.Text = $"{Math.Round(weeklyPct):0}%";
                UpdateWeeklyBarWidth(weeklyPct);

                var weeklyRem = _activeGroup.GetWeeklyRemaining(now);
                WeeklyResetTextBlock.Text = $"あと {weeklyRem.Days}日 {weeklyRem.Hours}時間 {weeklyRem.Minutes}分  {_activeGroup.WeeklyResetTime:MM/dd HH:mm}";
            }
            else
            {
                WeeklyPercentTextBlock.Text = "--%";
                UpdateWeeklyBarWidth(0);
                WeeklyResetTextBlock.Text = "週間枠データなし";
            }
        }
    }

    /// <summary>
    /// タスクバーの直上（ポップアップ位置）または保存位置に配置して表示する
    /// </summary>
    public void ShowAtPreferredPosition()
    {
        if (_settings.IsPinned && _settings.WindowLeft.HasValue && _settings.WindowTop.HasValue)
        {
            Left = _settings.WindowLeft.Value;
            Top = _settings.WindowTop.Value;
            ClampToVirtualScreen();
        }
        else
        {
            PositionNearTaskbar();
        }

        _lastShownUtc = DateTime.UtcNow;
        Show();
        Activate();
    }

    private void PositionNearTaskbar()
    {
        var workArea = SystemParameters.WorkArea;
        var margin = 8.0;

        Left = workArea.Right - Width - margin;
        Top = workArea.Bottom - Height - margin;

        // 念のため作業領域内に収める
        if (Left < workArea.Left + margin)
        {
            Left = workArea.Left + margin;
        }
        if (Top < workArea.Top + margin)
        {
            Top = workArea.Top + margin;
        }
    }

    private void ClampToVirtualScreen()
    {
        var leftBound = SystemParameters.VirtualScreenLeft;
        var topBound = SystemParameters.VirtualScreenTop;
        var rightBound = leftBound + SystemParameters.VirtualScreenWidth;
        var bottomBound = topBound + SystemParameters.VirtualScreenHeight;

        if (Left + Width > rightBound) Left = rightBound - Width;
        if (Top + Height > bottomBound) Top = bottomBound - Height;
        if (Left < leftBound) Left = leftBound;
        if (Top < topBound) Top = topBound;
    }

    private void UpdateWeeklyBarWidth(double percent)
    {
        var trackWidth = WeeklyBarTrack.ActualWidth;
        if (trackWidth <= 0)
        {
            trackWidth = 290.0;
        }

        var ratio = Math.Clamp(percent / 100.0, 0.0, 1.0);
        WeeklyBarFill.Width = Math.Max(0, trackWidth * ratio);
    }

    private void WeeklyBarTrack_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_activeGroup is null)
        {
            return;
        }

        if (string.Equals(_settings.DisplayMode, "Weekly", StringComparison.OrdinalIgnoreCase))
        {
            UpdateWeeklyBarWidth(_activeGroup.GetFiveHourRemainingFraction(DateTime.Now) * 100.0);
        }
        else if (_activeGroup.HasWeeklyBucket)
        {
            UpdateWeeklyBarWidth(_activeGroup.WeeklyRemainingPercent);
        }
    }

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_isResizing || e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        if (e.OriginalSource is FrameworkElement fe && IsInteractiveControl(fe))
        {
            return;
        }

        try
        {
            DragMove();
            if (_settings.IsPinned)
            {
                _settings.WindowLeft = Left;
                _settings.WindowTop = Top;
                BoundsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch
        {
            // DragMove中断時の例外は無視
        }
    }

    private static bool IsInteractiveControl(DependencyObject source)
    {
        var current = source;
        while (current is not null)
        {
            if (current is System.Windows.Controls.Primitives.ButtonBase ||
                current is System.Windows.Controls.ComboBox ||
                current is System.Windows.Controls.ComboBoxItem)
            {
                return true;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        // ポップアップモード時は外側クリックで自動格納（トレイクリック直後の競合防止）
        if (!_settings.IsPinned && (DateTime.UtcNow - _lastShownUtc).TotalMilliseconds > 220)
        {
            Hide();
        }
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_settings.IsPinned)
        {
            Hide();
        }
    }

    private void PinButton_Click(object sender, RoutedEventArgs e)
    {
        var nextPin = !_settings.IsPinned;
        _settings.IsPinned = nextPin;
        if (nextPin)
        {
            _settings.WindowLeft = Left;
            _settings.WindowTop = Top;
        }

        ApplyAppearance(_settings);
        PinChanged?.Invoke(this, nextPin);
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshRequested?.Invoke(this, EventArgs.Empty);
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        SettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void GroupComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressGroupSelection || _currentSnapshot is null)
        {
            return;
        }

        if (GroupComboBox.SelectedItem is string selectedName)
        {
            var matched = _currentSnapshot.Groups.FirstOrDefault(g =>
                string.Equals(g.GroupName, selectedName, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                _activeGroup = matched;
                _settings.SelectedGroupName = matched.GroupName;
                SelectedGroupChanged?.Invoke(this, matched.GroupName);
                UpdateCountdownTick();
            }
        }
    }

    private void ResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isResizing = true;
        _resizeStartScreenPoint = PointToScreen(e.GetPosition(this));
        _resizeStartWidth = Width;
        _resizeStartHeight = Height;
        ResizeGrip.CaptureMouse();
        e.Handled = true;
    }

    private void ResizeGrip_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isResizing)
        {
            return;
        }

        var current = PointToScreen(e.GetPosition(this));
        var deltaX = current.X - _resizeStartScreenPoint.X;
        var deltaY = current.Y - _resizeStartScreenPoint.Y;

        // 高DPI環境を考慮した比率補正
        var dpi = VisualTreeHelper.GetDpi(this);
        var nextWidth = Math.Clamp(_resizeStartWidth + (deltaX / dpi.DpiScaleX), MinWidth, MaxWidth);
        var nextHeight = Math.Clamp(_resizeStartHeight + (deltaY / dpi.DpiScaleY), MinHeight, MaxHeight);

        Width = nextWidth;
        Height = nextHeight;
    }

    private void ResizeGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isResizing)
        {
            return;
        }

        _isResizing = false;
        ResizeGrip.ReleaseMouseCapture();

        _settings.WindowWidth = Width;
        _settings.WindowHeight = Height;
        if (_settings.IsPinned)
        {
            _settings.WindowLeft = Left;
            _settings.WindowTop = Top;
        }
        BoundsChanged?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }
}
