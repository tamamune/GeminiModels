using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GeminiQuotaWidget.Views;

/// <summary>
/// 画面右上に表示される独自カスタムGUIバナー通知ウィンドウ（WPF製）
/// </summary>
public partial class CustomBannerWindow : Window
{
    private readonly DispatcherTimer _autoCloseTimer;
    private bool _isClosingWithFade;

    public CustomBannerWindow(string title, string message, System.Windows.Media.Color accentColor, int durationSeconds = 5)
    {
        InitializeComponent();

        TitleTextBlock.Text = title;
        MessageTextBlock.Text = message;
        AccentBar.Background = new SolidColorBrush(accentColor);

        _autoCloseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(Math.Max(2, durationSeconds))
        };
        _autoCloseTimer.Tick += (_, _) =>
        {
            _autoCloseTimer.Stop();
            StartFadeOutAndClose();
        };

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // 作業領域の右上に配置（フォーカスは奪わない）
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - ActualWidth - 16;
        Top = workArea.Top + 16;

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        BeginAnimation(OpacityProperty, fadeIn);

        _autoCloseTimer.Start();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        _autoCloseTimer.Stop();
        StartFadeOutAndClose();
    }

    private void StartFadeOutAndClose()
    {
        if (_isClosingWithFade)
        {
            return;
        }

        _isClosingWithFade = true;
        var fadeOut = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(220));
        fadeOut.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fadeOut);
    }
}
