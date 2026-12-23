namespace GeminiQuotaWidget.Models;

/// <summary>
/// モデルグループ単位のクォータ情報（5時間枠および週間枠）
/// </summary>
public sealed class QuotaGroupSnapshot
{
    /// <summary>表示用のグループ名（例: Gemini / Pro / Flash）</summary>
    public string GroupName { get; set; } = "Gemini";

    /// <summary>識別子</summary>
    public string GroupId { get; set; } = "gemini";

    /// <summary>5時間枠の使用率（0〜100%）</summary>
    public double FiveHourUsagePercent { get; set; }

    /// <summary>5時間枠のリセット予定時刻（ローカル時刻）</summary>
    public DateTime FiveHourResetTime { get; set; } = DateTime.Now.AddHours(5);

    /// <summary>5時間枠の総期間（通常5時間）</summary>
    public TimeSpan FiveHourWindow { get; set; } = TimeSpan.FromHours(5);

    /// <summary>週間枠の残量（0〜100%）</summary>
    public double WeeklyRemainingPercent { get; set; } = 100.0;

    /// <summary>週間枠の使用率（0〜100%）</summary>
    public double WeeklyUsagePercent => Math.Clamp(100.0 - WeeklyRemainingPercent, 0.0, 100.0);

    /// <summary>週間枠のリセット予定時刻（ローカル時刻）</summary>
    public DateTime WeeklyResetTime { get; set; } = DateTime.Now.AddDays(7);

    /// <summary>週間枠データが含まれているか</summary>
    public bool HasWeeklyBucket { get; set; } = true;

    /// <summary>
    /// 指定時刻における5時間枠の残り時間を取得する
    /// </summary>
    public TimeSpan GetFiveHourRemaining(DateTime now)
    {
        var remaining = FiveHourResetTime - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>
    /// 5時間枠の残り時間比率（0.0〜1.0）を取得する
    /// </summary>
    public double GetFiveHourRemainingFraction(DateTime now)
    {
        if (FiveHourWindow <= TimeSpan.Zero)
        {
            return 0.0;
        }

        var remaining = GetFiveHourRemaining(now);
        return Math.Clamp(remaining.TotalSeconds / FiveHourWindow.TotalSeconds, 0.0, 1.0);
    }

    /// <summary>
    /// 指定時刻における週間枠の残り時間を取得する
    /// </summary>
    public TimeSpan GetWeeklyRemaining(DateTime now)
    {
        var remaining = WeeklyResetTime - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>
    /// 経過時間と使用率から消費ペースの簡易予測テキストを返す
    /// </summary>
    public string GetPaceStatusText(DateTime now)
    {
        var remaining = GetFiveHourRemaining(now);
        if (remaining <= TimeSpan.Zero)
        {
            return "リセット時刻に到達しました";
        }

        var totalSeconds = Math.Max(1.0, FiveHourWindow.TotalSeconds);
        var elapsedFraction = Math.Clamp(1.0 - (remaining.TotalSeconds / totalSeconds), 0.0, 1.0);
        var usageFraction = Math.Clamp(FiveHourUsagePercent / 100.0, 0.0, 1.0);

        if (usageFraction >= 0.95)
        {
            return "上限間近 — リセット待ち推奨";
        }

        if (elapsedFraction < 0.05)
        {
            return usageFraction > 0.15 ? "序盤ペース速め" : "ペース良好";
        }

        var projectedUsage = usageFraction / elapsedFraction;
        if (projectedUsage >= 1.25)
        {
            return "ペース速め — 上限到達の可能性";
        }

        if (projectedUsage >= 1.0)
        {
            return "やや速め — 上限に注意";
        }

        return "ペース良好 — 余裕あり";
    }
}

/// <summary>
/// 取得結果全体のスナップショット
/// </summary>
public sealed class QuotaSnapshot
{
    /// <summary>実データ（agy CLI）から取得できたか</summary>
    public bool IsLive { get; set; }

    /// <summary>デモデータとして表示中か</summary>
    public bool IsDemo { get; set; }

    /// <summary>取得日時（ローカル時刻）</summary>
    public DateTime FetchedAt { get; set; } = DateTime.Now;

    /// <summary>ステータス要約文</summary>
    public string StatusMessage { get; set; } = string.Empty;

    /// <summary>利用可能なモデルグループ一覧</summary>
    public List<QuotaGroupSnapshot> Groups { get; set; } = [];

    /// <summary>エラー詳細（未接続時など）</summary>
    public string? ErrorDetail { get; set; }
}
