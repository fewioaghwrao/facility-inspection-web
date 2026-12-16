using System.Text.Json;
using System.Text.Json.Nodes;

namespace FacilityInspection.Desktop.Infrastructure;

/// <summary>
/// 設定。
/// - 接続先（サーバーの URL）は実行ファイルと同じフォルダの appsettings.json の "Api:BaseUrl" で決める（画面では変えない）
/// - 最後のログインIDだけを利用者ごとの settings.json に保存する（パスワード・Cookie は保存しない）
///   保存先：Windows は %APPDATA%\FacilityInspection、macOS は ~/Library/Application Support/FacilityInspection、Linux は ~/.config/FacilityInspection
/// </summary>
public sealed class AppSettings
{
    public const string DefaultServerUrl = "https://facility-api.oybusin.com/";

    /// <summary>appsettings.json の "Api:BaseUrl"。</summary>
    public string ServerUrl { get; init; } = DefaultServerUrl;

    /// <summary>appsettings.json が読めなかったときの理由（ログイン画面に出す）。</summary>
    public string? ConfigError { get; init; }

    public string? LastLoginId { get; set; }

    private static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "appsettings.json");

    /// <summary>利用者ごとの設定ファイル（テストでは一時フォルダにする）。</summary>
    public string UserFilePath { get; init; } = DefaultUserFilePath;

    private static string DefaultUserFilePath
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FacilityInspection", "settings.json");

    public static AppSettings Load()
    {
        var (serverUrl, error) = LoadServerUrl();
        return new AppSettings { ServerUrl = serverUrl, ConfigError = error, LastLoginId = LoadLastLoginId() };
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(UserFilePath)!);
            var json = new JsonObject { ["LastLoginId"] = LastLoginId };
            File.WriteAllText(UserFilePath, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 保存できなくても動作は続ける
        }
    }

    private static (string Url, string? Error) LoadServerUrl()
    {
        try
        {
            if (!File.Exists(ConfigPath))
            {
                return (DefaultServerUrl, null);
            }

            var root = JsonNode.Parse(File.ReadAllText(ConfigPath), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var url = root?["Api"]?["BaseUrl"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(url) ? (DefaultServerUrl, null) : (url.Trim(), null);
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException)
        {
            return (DefaultServerUrl, $"appsettings.json を読み込めませんでした（{e.Message}）。既定の接続先を使います。");
        }
    }

    private static string? LoadLastLoginId()
    {
        try
        {
            return File.Exists(DefaultUserFilePath) ? JsonNode.Parse(File.ReadAllText(DefaultUserFilePath))?["LastLoginId"]?.GetValue<string>() : null;
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null; // 壊れた設定は捨てる
        }
    }
}
