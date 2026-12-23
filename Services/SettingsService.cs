using System.IO;
using System.Text.Json;
using GeminiQuotaWidget.Models;
using Microsoft.Win32;

namespace GeminiQuotaWidget.Services;

/// <summary>
/// アプリ設定のJSON読み書きおよびWindowsスタートアップ登録を管理するサービス
/// </summary>
public sealed class SettingsService
{
    private const string StartupRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "GeminiQuotaWidget";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsFilePath;

    public SettingsService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "GeminiQuotaWidget");
        _settingsFilePath = Path.Combine(dir, "settings.json");
    }

    /// <summary>設定ファイルの保存先パス</summary>
    public string SettingsFilePath => _settingsFilePath;

    /// <summary>
    /// 設定ファイルを読み込む（存在しない・破損時はデフォルト値を返す）
    /// </summary>
    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                var json = File.ReadAllText(_settingsFilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings is not null)
                {
                    Normalize(settings);
                    settings.RunAtStartup = IsStartupEnabled();
                    return settings;
                }
            }
        }
        catch
        {
            // 読み込み失敗時はデフォルト設定で続行する
        }

        var fallback = new AppSettings
        {
            RunAtStartup = IsStartupEnabled()
        };
        return fallback;
    }

    /// <summary>
    /// 設定をファイルへ保存し、スタートアップ設定も同期する
    /// </summary>
    public void Save(AppSettings settings)
    {
        Normalize(settings);

        try
        {
            var dir = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_settingsFilePath, json);
        }
        catch
        {
            // 書き込み失敗はUI操作を阻害しないよう握りつぶす
        }

        SetStartupEnabled(settings.RunAtStartup);
    }

    /// <summary>
    /// Windowsスタートアップに登録されているか確認する
    /// </summary>
    public bool IsStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath, writable: false);
            var value = key?.GetValue(StartupValueName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Windowsスタートアップ登録をON/OFFする
    /// </summary>
    public void SetStartupEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(StartupRegistryPath, writable: true);

            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(StartupValueName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(StartupValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // レジストリ権限エラー等は無視して続行する
        }
    }

    private static void Normalize(AppSettings settings)
    {
        settings.Opacity = Math.Clamp(settings.Opacity, 0.4, 1.0);
        settings.RefreshIntervalMinutes = Math.Clamp(settings.RefreshIntervalMinutes, 1, 60);
        settings.WindowWidth = Math.Clamp(settings.WindowWidth, 260, 720);
        settings.WindowHeight = Math.Clamp(settings.WindowHeight, 250, 720);
        settings.DemoFiveHourUsagePercent = Math.Clamp(settings.DemoFiveHourUsagePercent, 0, 100);
        settings.DemoWeeklyRemainingPercent = Math.Clamp(settings.DemoWeeklyRemainingPercent, 0, 100);
        settings.DisplayMode = string.Equals(settings.DisplayMode, "Weekly", StringComparison.OrdinalIgnoreCase)
            ? "Weekly"
            : "FiveHour";
    }
}
