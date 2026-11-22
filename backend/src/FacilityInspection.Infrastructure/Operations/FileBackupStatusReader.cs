using System.Text.Json;
using FacilityInspection.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace FacilityInspection.Infrastructure.Operations;

/// <summary>
/// {RootPath}/*/manifest.json を読む。マニフェストは backup スクリプトが書き出す（scripts/backup-local.ps1 ほか）。
/// 壊れたマニフェストは無視してログに残す。
/// </summary>
public sealed class FileBackupStatusReader(string rootPath, ILogger<FileBackupStatusReader> logger) : IBackupStatusReader
{
    public const string ManifestFileName = "manifest.json";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<BackupManifest>> ReadRecentAsync(int max, CancellationToken cancellationToken = default)
    {
        var root = new DirectoryInfo(rootPath);
        if (!root.Exists)
        {
            return [];
        }

        var manifests = new List<BackupManifest>();
        foreach (var dir in root.EnumerateDirectories())
        {
            var file = Path.Combine(dir.FullName, ManifestFileName);
            if (!File.Exists(file))
            {
                continue;
            }

            try
            {
                // File.ReadAllTextAsync は BOM を取り除く（Windows PowerShell 5.1 の UTF-8 出力対策）
                var json = await File.ReadAllTextAsync(file, cancellationToken);
                var manifest = JsonSerializer.Deserialize<BackupManifest>(json, JsonOptions);
                if (manifest is not null && !string.IsNullOrWhiteSpace(manifest.BackupSetId))
                {
                    manifests.Add(manifest);
                }
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "Invalid backup manifest in {Directory}", dir.Name);
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Cannot read backup manifest in {Directory}", dir.Name);
            }
        }

        return manifests.OrderByDescending(m => m.StartedAtUtc).Take(max).ToList();
    }
}
