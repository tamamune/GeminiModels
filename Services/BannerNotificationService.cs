using System.Windows;
using GeminiQuotaWidget.Views;

namespace GeminiQuotaWidget.Services;

/// <summary>
/// 画面右上に独自のカスタムGUIバナー通知（WPF製）を表示するサービス
/// </summary>
public sealed class BannerNotificationService
{
    private CustomBannerWindow? _currentBanner;

    /// <summary>
    /// 独自GUIバナー通知を表示する（既存の通知があれば閉じる）
    /// </summary>
    public void Show(string title, string message, System.Windows.Media.Color accentColor, int durationSeconds = 5)
    {
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            try
            {
                if (_currentBanner is not null)
                {
                    _currentBanner.Close();
                    _currentBanner = null;
                }

                var banner = new CustomBannerWindow(title, message, accentColor, durationSeconds);
                banner.Closed += (_, _) =>
                {
                    if (ReferenceEquals(_currentBanner, banner))
                    {
                        _currentBanner = null;
                    }
                };
                _currentBanner = banner;
                banner.Show();
            }
            catch
            {
                // 通知表示エラーでアプリ本体を停止させない
            }
        });
    }

    public void ShowInfo(string title, string message)
        => Show(title, message, System.Windows.Media.Color.FromRgb(0x00, 0xE8, 0xD5));

    public void ShowWarning(string title, string message)
        => Show(title, message, System.Windows.Media.Color.FromRgb(0xFF, 0xE1, 0x5A), 6);

    public void ShowDanger(string title, string message)
        => Show(title, message, System.Windows.Media.Color.FromRgb(0xFF, 0x5A, 0x6E), 7);
}
