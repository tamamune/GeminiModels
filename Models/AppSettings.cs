namespace GeminiQuotaWidget.Models;

/// <summary>
/// アプリケーション設定（%APPDATA%\GeminiQuotaWidget\settings.json に永続化）
/// </summary>
public sealed class AppSettings
{
    /// <summary>ピン留め（常時表示）モードか</summary>
    public bool IsPinned { get; set; }

    /// <summary>ピン留め時のウィンドウ左端位置（未設定時は null）</summary>
    public double? WindowLeft { get; set; }

    /// <summary>ピン留め時のウィンドウ上端位置（未設定時は null）</summary>
    public double? WindowTop { get; set; }

    /// <summary>ウィンドウ幅</summary>
    public double WindowWidth { get; set; } = 360;

    /// <summary>ウィンドウ高さ</summary>
    public double WindowHeight { get; set; } = 340;

    /// <summary>カード全体の不透明度（0.4〜1.0）</summary>
    public double Opacity { get; set; } = 0.96;

    /// <summary>最前面固定（ピン留め時または常時適用）</summary>
    public bool AlwaysOnTopWhenPinned { get; set; } = true;

    /// <summary>自動更新間隔（分）</summary>
    public int RefreshIntervalMinutes { get; set; } = 3;

    /// <summary>agy.exe のカスタムパス（空の場合は自動検出）</summary>
    public string CustomAgyPath { get; set; } = string.Empty;

    /// <summary>デモモードを有効にするか</summary>
    public bool DemoMode { get; set; } = true;

    /// <summary>デモ用の5時間枠使用率（0〜100）</summary>
    public double DemoFiveHourUsagePercent { get; set; } = 34;

    /// <summary>デモ用の週間残量（0〜100）</summary>
    public double DemoWeeklyRemainingPercent { get; set; } = 90;

    /// <summary>表示モード（"FiveHour" または "Weekly"）</summary>
    public string DisplayMode { get; set; } = "FiveHour";

    /// <summary>選択中のモデルグループ名</summary>
    public string SelectedGroupName { get; set; } = "Gemini";

    /// <summary>80%到達バナー通知を有効にするか</summary>
    public bool NotifyAt80Percent { get; set; } = true;

    /// <summary>95%到達バナー通知を有効にするか</summary>
    public bool NotifyAt95Percent { get; set; } = true;

    /// <summary>5時間枠リセット完了バナー通知を有効にするか</summary>
    public bool NotifyOnReset { get; set; } = true;

    /// <summary>Windows起動時の自動起動を有効にするか</summary>
    public bool RunAtStartup { get; set; }
}
