using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GeminiQuotaWidget.Services;

/// <summary>
/// タスクバー（システムトレイ）アイコンの動的描画およびコンテキストメニュー管理を行うサービス
/// </summary>
public sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _pinMenuItem;
    private readonly ToolStripMenuItem _fiveHourModeMenuItem;
    private readonly ToolStripMenuItem _weeklyModeMenuItem;
    private readonly ToolStripMenuItem _demoMenuItem;
    private readonly ToolStripMenuItem _startupMenuItem;
    private IntPtr _currentIconHandle = IntPtr.Zero;
    private int _lastRenderedPercent = -1;
    private bool _lastRenderedWeeklyMode;
    private bool _disposed;

    public event EventHandler? ToggleWindowRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? OpenTaskbarSettingsRequested;
    public event EventHandler<bool>? PinToggled;
    public event EventHandler<string>? DisplayModeSelected;
    public event EventHandler<bool>? DemoToggled;
    public event EventHandler<bool>? StartupToggled;
    public event EventHandler? ExitRequested;

    public TrayIconService()
    {
        var menu = new ContextMenuStrip();

        var toggleItem = new ToolStripMenuItem("表示 / 非表示");
        toggleItem.Click += (_, _) => ToggleWindowRequested?.Invoke(this, EventArgs.Empty);

        _pinMenuItem = new ToolStripMenuItem("ピン留め（常時表示）") { CheckOnClick = true };
        _pinMenuItem.Click += (_, _) => PinToggled?.Invoke(this, _pinMenuItem.Checked);

        _fiveHourModeMenuItem = new ToolStripMenuItem("表示モード: 5時間枠");
        _fiveHourModeMenuItem.Click += (_, _) => DisplayModeSelected?.Invoke(this, "FiveHour");

        _weeklyModeMenuItem = new ToolStripMenuItem("表示モード: 週間枠");
        _weeklyModeMenuItem.Click += (_, _) => DisplayModeSelected?.Invoke(this, "Weekly");

        var refreshItem = new ToolStripMenuItem("今すぐ更新");
        refreshItem.Click += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);

        _demoMenuItem = new ToolStripMenuItem("デモモード") { CheckOnClick = true };
        _demoMenuItem.Click += (_, _) => DemoToggled?.Invoke(this, _demoMenuItem.Checked);

        var taskbarItem = new ToolStripMenuItem("タスクバー常時表示の設定を開く...");
        taskbarItem.Click += (_, _) => OpenTaskbarSettingsRequested?.Invoke(this, EventArgs.Empty);

        var settingsItem = new ToolStripMenuItem("設定...");
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);

        _startupMenuItem = new ToolStripMenuItem("Windows 起動時に自動起動") { CheckOnClick = true };
        _startupMenuItem.Click += (_, _) => StartupToggled?.Invoke(this, _startupMenuItem.Checked);

        var exitItem = new ToolStripMenuItem("終了");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        menu.Items.Add(toggleItem);
        menu.Items.Add(_pinMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_fiveHourModeMenuItem);
        menu.Items.Add(_weeklyModeMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(refreshItem);
        menu.Items.Add(_demoMenuItem);
        menu.Items.Add(taskbarItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_startupMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Text = "Gemini クォータ監視",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleWindowRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        UpdateIcon(0, "Gemini クォータ監視 - 起動中");
    }

    /// <summary>
    /// コンテキストメニューのチェック状態を同期する
    /// </summary>
    public void SyncMenuState(bool isPinned, bool isDemo, bool runAtStartup, string displayMode = "FiveHour")
    {
        var isWeekly = string.Equals(displayMode, "Weekly", StringComparison.OrdinalIgnoreCase);
        _pinMenuItem.Checked = isPinned;
        _demoMenuItem.Checked = isDemo;
        _startupMenuItem.Checked = runAtStartup;
        _fiveHourModeMenuItem.Checked = !isWeekly;
        _weeklyModeMenuItem.Checked = isWeekly;
    }

    /// <summary>
    /// トレイアイコンの円ゲージ・数値およびツールチップを更新する
    /// </summary>
    public void UpdateIcon(double usagePercent, string tooltip, bool isWeeklyMode = false)
    {
        // NotifyIcon.Text は 63 文字制限があるため安全に切り詰める
        var safeTooltip = tooltip.Length > 63 ? tooltip[..63] : tooltip;
        _notifyIcon.Text = safeTooltip;

        var rounded = (int)Math.Clamp(Math.Round(usagePercent), 0, 100);
        if (rounded == _lastRenderedPercent && isWeeklyMode == _lastRenderedWeeklyMode && _currentIconHandle != IntPtr.Zero)
        {
            return;
        }

        _lastRenderedPercent = rounded;
        _lastRenderedWeeklyMode = isWeeklyMode;
        var newIcon = CreateGaugeIcon(rounded, isWeeklyMode, out var newHandle);

        var oldIcon = _notifyIcon.Icon;
        var oldHandle = _currentIconHandle;

        _notifyIcon.Icon = newIcon;
        _currentIconHandle = newHandle;

        oldIcon?.Dispose();
        if (oldHandle != IntPtr.Zero)
        {
            DestroyIcon(oldHandle);
        }
    }

    private static Icon CreateGaugeIcon(int usagePercent, bool isWeeklyMode, out IntPtr hIcon)
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            // 背景のダークネイビー円
            using (var bgBrush = new SolidBrush(Color.FromArgb(245, 13, 27, 48)))
            {
                g.FillEllipse(bgBrush, 1, 1, size - 2, size - 2);
            }

            // トラック円
            using (var trackPen = new Pen(Color.FromArgb(255, 39, 76, 114), 3.4f))
            {
                g.DrawEllipse(trackPen, 3.2f, 3.2f, size - 6.4f, size - 6.4f);
            }

            // 進捗アーク色（5時間枠: シアン/黄/赤、週間枠: ゴールド/橙/赤）
            Color arcColor;
            if (isWeeklyMode)
            {
                arcColor = usagePercent >= 95
                    ? Color.FromArgb(255, 255, 90, 110)
                    : usagePercent >= 80
                        ? Color.FromArgb(255, 255, 167, 38)
                        : Color.FromArgb(255, 255, 232, 102);
            }
            else
            {
                arcColor = usagePercent >= 95
                    ? Color.FromArgb(255, 255, 90, 110)
                    : usagePercent >= 80
                        ? Color.FromArgb(255, 255, 225, 90)
                        : Color.FromArgb(255, 0, 232, 213);
            }

            var sweepAngle = Math.Clamp(usagePercent / 100f * 360f, 0f, 359.5f);
            if (sweepAngle > 0.5f)
            {
                using var arcPen = new Pen(arcColor, 3.4f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                g.DrawArc(arcPen, 3.2f, 3.2f, size - 6.4f, size - 6.4f, -90f, sweepAngle);
            }

            // 中央の使用率テキスト
            var label = usagePercent >= 100 ? "99" : usagePercent.ToString();
            using var font = new Font("Segoe UI", label.Length >= 2 ? 9.5f : 11f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidColorBrushLikeWrapper(Color.White).Brush;
            var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };
            g.DrawString(label, font, textBrush, new RectangleF(0, 1, size, size), format);
        }

        hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    private readonly struct SolidColorBrushLikeWrapper(Color color)
    {
        public SolidBrush Brush { get; } = new SolidBrush(color);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        var oldIcon = _notifyIcon.Icon;
        _notifyIcon.Dispose();
        oldIcon?.Dispose();

        if (_currentIconHandle != IntPtr.Zero)
        {
            DestroyIcon(_currentIconHandle);
            _currentIconHandle = IntPtr.Zero;
        }
    }
}
