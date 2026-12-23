using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using GeminiQuotaWidget.Models;

namespace GeminiQuotaWidget.Services;

/// <summary>
/// Antigravity CLI (agy) からクォータ情報を取得するプロバイダー
/// </summary>
public sealed class AgyQuotaProvider
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// 現在のデモ用リセット基準時刻（カウントダウンが連続して動くよう起動時に固定）
    /// </summary>
    private readonly DateTime _demoFiveHourReset = DateTime.Now.AddMinutes(48);
    private readonly DateTime _demoWeeklyReset = DateTime.Now.AddDays(6).AddHours(19).AddMinutes(48);

    /// <summary>
    /// 検出された agy 実行ファイルのパスを返す（見つからない場合は null）
    /// </summary>
    public string? FindAgyExecutable(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            return customPath;
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var defaultCandidates = new[]
        {
            Path.Combine(localAppData, "agy", "bin", "agy.exe"),
            Path.Combine(localAppData, "Programs", "Antigravity", "bin", "agy.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "agy.exe")
        };

        foreach (var candidate in defaultCandidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            var names = new[] { "agy.exe", "agy.cmd" };
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = dir.Trim().Trim('"');
                if (string.IsNullOrEmpty(trimmed))
                {
                    continue;
                }

                foreach (var name in names)
                {
                    var full = Path.Combine(trimmed, name);
                    if (File.Exists(full))
                    {
                        return full;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// クォータ情報を非同期で取得する
    /// </summary>
    public async Task<QuotaSnapshot> FetchAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        if (settings.DemoMode)
        {
            return CreateDemoSnapshot(settings, "デモモード表示中");
        }

        var agyPath = FindAgyExecutable(settings.CustomAgyPath);
        if (string.IsNullOrEmpty(agyPath))
        {
            return CreateDemoSnapshot(
                settings,
                "agy CLI 未検出: デモ表示中（設定から連携可能）",
                "agy.exe が見つかりません。Antigravity CLI をインストールするか、設定画面でパスを指定してください。");
        }

        // 第1候補: agy usage --json
        var primary = await RunCommandAsync(agyPath, "usage --json", cancellationToken).ConfigureAwait(false);
        if (primary.Success && TryParseUsageJson(primary.StdOut, out var groups) && groups.Count > 0)
        {
            return new QuotaSnapshot
            {
                IsLive = true,
                IsDemo = false,
                FetchedAt = DateTime.Now,
                StatusMessage = "LIVE",
                Groups = groups
            };
        }

        // 第2候補: agy -p "/usage" --output-format json
        var secondary = await RunCommandAsync(agyPath, "-p \"/usage\" --output-format json", cancellationToken).ConfigureAwait(false);
        if (secondary.Success && TryParseUsageJson(secondary.StdOut, out var fallbackGroups) && fallbackGroups.Count > 0)
        {
            return new QuotaSnapshot
            {
                IsLive = true,
                IsDemo = false,
                FetchedAt = DateTime.Now,
                StatusMessage = "LIVE",
                Groups = fallbackGroups
            };
        }

        var error = !string.IsNullOrWhiteSpace(primary.Error)
            ? primary.Error
            : !string.IsNullOrWhiteSpace(secondary.Error)
                ? secondary.Error
                : "クォータJSONの解析に失敗しました（ログイン状態をご確認ください）。";

        return CreateDemoSnapshot(
            settings,
            "取得失敗: フォールバック表示中",
            error);
    }

    /// <summary>
    /// 指定されたパスで agy CLI の接続テストを実行する
    /// </summary>
    public async Task<(bool Ok, string Message)> TestConnectionAsync(string? customPath, CancellationToken cancellationToken = default)
    {
        var agyPath = FindAgyExecutable(customPath);
        if (string.IsNullOrEmpty(agyPath))
        {
            return (false, "agy.exe が見つかりませんでした。インストール先またはカスタムパスを確認してください。");
        }

        var result = await RunCommandAsync(agyPath, "usage --json", cancellationToken).ConfigureAwait(false);
        if (result.Success && TryParseUsageJson(result.StdOut, out var groups) && groups.Count > 0)
        {
            return (true, $"接続成功: {agyPath}\n取得グループ数: {groups.Count} ({string.Join(", ", groups.Select(g => g.GroupName))})");
        }

        var fallback = await RunCommandAsync(agyPath, "-p \"/usage\" --output-format json", cancellationToken).ConfigureAwait(false);
        if (fallback.Success && TryParseUsageJson(fallback.StdOut, out var fbGroups) && fbGroups.Count > 0)
        {
            return (true, $"接続成功（フォールバック形式）: {agyPath}\n取得グループ数: {fbGroups.Count}");
        }

        var detail = string.IsNullOrWhiteSpace(result.Error) ? fallback.Error : result.Error;
        return (false, $"agy.exe は検出されましたが、取得に失敗しました。\nパス: {agyPath}\n詳細: {detail}");
    }

    /// <summary>
    /// デモ表示用のスナップショットを生成する
    /// </summary>
    public QuotaSnapshot CreateDemoSnapshot(AppSettings settings, string statusMessage, string? errorDetail = null)
    {
        var now = DateTime.Now;
        var fiveHourReset = _demoFiveHourReset > now ? _demoFiveHourReset : now.AddMinutes(48);
        var weeklyReset = _demoWeeklyReset > now ? _demoWeeklyReset : now.AddDays(6).AddHours(19).AddMinutes(48);

        return new QuotaSnapshot
        {
            IsLive = false,
            IsDemo = true,
            FetchedAt = now,
            StatusMessage = statusMessage,
            ErrorDetail = errorDetail,
            Groups =
            [
                new QuotaGroupSnapshot
                {
                    GroupName = "Gemini",
                    GroupId = "gemini",
                    FiveHourUsagePercent = settings.DemoFiveHourUsagePercent,
                    FiveHourResetTime = fiveHourReset,
                    FiveHourWindow = TimeSpan.FromHours(5),
                    WeeklyRemainingPercent = settings.DemoWeeklyRemainingPercent,
                    WeeklyResetTime = weeklyReset,
                    HasWeeklyBucket = true
                }
            ]
        };
    }

    private static async Task<(bool Success, string StdOut, string Error)> RunCommandAsync(
        string exePath,
        string arguments,
        CancellationToken cancellationToken)
    {
        try
        {
            var isCmd = exePath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
            var psi = new ProcessStartInfo
            {
                FileName = isCmd ? "cmd.exe" : exePath,
                Arguments = isCmd ? $"/c \"\"{exePath}\" {arguments}\"" : arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };

            using var process = Process.Start(psi);
            if (process is null)
            {
                return (false, string.Empty, "プロセスを起動できませんでした。");
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(CommandTimeout);

            var stdOutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stdErrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);

            var stdOut = await stdOutTask.ConfigureAwait(false);
            var stdErr = await stdErrTask.ConfigureAwait(false);

            if (process.ExitCode != 0)
            {
                var errMsg = string.IsNullOrWhiteSpace(stdErr) ? $"終了コード {process.ExitCode}" : stdErr.Trim();
                return (false, stdOut, errMsg);
            }

            return (true, stdOut, stdErr.Trim());
        }
        catch (OperationCanceledException)
        {
            return (false, string.Empty, "コマンド実行がタイムアウトしました。");
        }
        catch (Exception ex)
        {
            return (false, string.Empty, ex.Message);
        }
    }

    /// <summary>
    /// agy CLI の /usage JSON 出力を柔軟に解析する
    /// </summary>
    public static bool TryParseUsageJson(string rawOutput, out List<QuotaGroupSnapshot> groups)
    {
        groups = [];
        if (string.IsNullOrWhiteSpace(rawOutput))
        {
            return false;
        }

        // 前後にログ行が混じる場合でも JSON 本体だけを切り出す
        var jsonText = ExtractJsonPayload(rawOutput);
        if (jsonText is null)
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;

            JsonElement groupsArray = default;
            var foundGroups =
                TryGetNestedArray(root, ["command", "data", "groups"], out groupsArray) ||
                TryGetNestedArray(root, ["data", "groups"], out groupsArray) ||
                TryGetNestedArray(root, ["groups"], out groupsArray);

            if (!foundGroups)
            {
                // ルート直下に buckets がある場合も1グループとして扱う
                if (TryGetNestedArray(root, ["command", "data", "buckets"], out var singleBuckets) ||
                    TryGetNestedArray(root, ["data", "buckets"], out singleBuckets) ||
                    TryGetNestedArray(root, ["buckets"], out singleBuckets))
                {
                    var single = ParseGroupElement("Gemini", "gemini", singleBuckets);
                    if (single is not null)
                    {
                        groups.Add(single);
                    }
                }

                return groups.Count > 0;
            }

            foreach (var groupEl in groupsArray.EnumerateArray())
            {
                if (groupEl.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var name = TryGetString(groupEl, "name", "display_name", "label", "id") ?? "Gemini";
                var id = TryGetString(groupEl, "id", "name") ?? name.ToLowerInvariant();

                if (!groupEl.TryGetProperty("buckets", out var bucketsEl) || bucketsEl.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var parsed = ParseGroupElement(name, id, bucketsEl);
                if (parsed is not null)
                {
                    groups.Add(parsed);
                }
            }

            // Gemini を含むグループを先頭へ並べる
            groups = groups
                .OrderByDescending(g => g.GroupName.Contains("gemini", StringComparison.OrdinalIgnoreCase) ||
                                        g.GroupId.Contains("gemini", StringComparison.OrdinalIgnoreCase))
                .ToList();

            return groups.Count > 0;
        }
        catch
        {
            return false;
        }
    }

    private static QuotaGroupSnapshot? ParseGroupElement(string name, string id, JsonElement bucketsEl)
    {
        var snapshot = new QuotaGroupSnapshot
        {
            GroupName = name,
            GroupId = id,
            HasWeeklyBucket = false
        };

        var hasAny = false;
        var hasFiveHour = false;

        foreach (var bucket in bucketsEl.EnumerateArray())
        {
            if (bucket.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var key = $"{TryGetString(bucket, "window", "id", "name", "label", "period") ?? string.Empty}".ToLowerInvariant();

            if (!TryExtractRemainingFraction(bucket, out var remainingFraction))
            {
                continue;
            }

            var resetTime = TryExtractResetTime(bucket);
            var isWeekly = key.Contains("week") || key.Contains("7d") || key.Contains("168h");
            var isFiveHour = key.Contains("5h") || key.Contains("five") || key.Contains("hour") || key.Contains("short");

            if (isWeekly)
            {
                snapshot.WeeklyRemainingPercent = Math.Clamp(remainingFraction * 100.0, 0.0, 100.0);
                snapshot.WeeklyResetTime = resetTime ?? DateTime.Now.AddDays(7);
                snapshot.HasWeeklyBucket = true;
                hasAny = true;
            }
            else if (isFiveHour || !hasFiveHour)
            {
                snapshot.FiveHourUsagePercent = Math.Clamp((1.0 - remainingFraction) * 100.0, 0.0, 100.0);
                snapshot.FiveHourResetTime = resetTime ?? DateTime.Now.AddHours(5);
                snapshot.FiveHourWindow = TimeSpan.FromHours(5);
                hasFiveHour = true;
                hasAny = true;
            }
        }

        return hasAny ? snapshot : null;
    }

    private static bool TryExtractRemainingFraction(JsonElement bucket, out double remainingFraction)
    {
        if (TryGetDouble(bucket, out var remFrac, "remaining_fraction", "remainingFraction"))
        {
            remainingFraction = Math.Clamp(remFrac, 0.0, 1.0);
            return true;
        }

        if (TryGetDouble(bucket, out var usedFrac, "used_fraction", "usedFraction"))
        {
            remainingFraction = Math.Clamp(1.0 - usedFrac, 0.0, 1.0);
            return true;
        }

        if (TryGetDouble(bucket, out var remPct, "remaining_percent", "remainingPercent"))
        {
            remainingFraction = Math.Clamp(remPct / 100.0, 0.0, 1.0);
            return true;
        }

        if (TryGetDouble(bucket, out var usedPct, "used_percent", "usedPercent", "usage_percent"))
        {
            remainingFraction = Math.Clamp(1.0 - (usedPct / 100.0), 0.0, 1.0);
            return true;
        }

        remainingFraction = 1.0;
        return false;
    }

    private static DateTime? TryExtractResetTime(JsonElement bucket)
    {
        foreach (var propName in new[] { "reset_time", "resetTime", "resets_at", "resetsAt" })
        {
            if (!bucket.TryGetProperty(propName, out var el))
            {
                continue;
            }

            if (el.ValueKind == JsonValueKind.String)
            {
                var text = el.GetString();
                if (!string.IsNullOrWhiteSpace(text) &&
                    DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
                {
                    return dto.ToLocalTime().DateTime;
                }
            }
            else if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var unix))
            {
                // ミリ秒エポックと秒エポックの両方に対応
                var dto = unix > 10_000_000_000
                    ? DateTimeOffset.FromUnixTimeMilliseconds(unix)
                    : DateTimeOffset.FromUnixTimeSeconds(unix);
                return dto.ToLocalTime().DateTime;
            }
        }

        return null;
    }

    private static bool TryGetNestedArray(JsonElement root, string[] path, out JsonElement result)
    {
        result = root;
        foreach (var segment in path)
        {
            if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty(segment, out result))
            {
                return false;
            }
        }

        return result.ValueKind == JsonValueKind.Array;
    }

    private static string? TryGetString(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String)
            {
                var value = el.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
        }

        return null;
    }

    private static bool TryGetDouble(JsonElement obj, out double value, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var el))
            {
                if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out value))
                {
                    return true;
                }

                if (el.ValueKind == JsonValueKind.String &&
                    double.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    return true;
                }
            }
        }

        value = 0;
        return false;
    }

    private static string? ExtractJsonPayload(string raw)
    {
        var start = raw.IndexOf('{');
        var end = raw.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            return raw[start..(end + 1)];
        }

        return null;
    }
}
