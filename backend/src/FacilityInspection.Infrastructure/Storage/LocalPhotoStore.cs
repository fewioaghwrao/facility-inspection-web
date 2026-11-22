using System.Security.Cryptography;
using System.Text.RegularExpressions;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;

namespace FacilityInspection.Infrastructure.Storage;

/// <summary>
/// ローカルファイルシステム（VPS の非公開ボリューム）上の写真ストレージ。
/// <code>
/// {root}/staging/{key}   受信直後（未確定）
/// {root}/active/{key}    確定済み（Ready）
/// {root}/trash/{key}     削除・未参照の退避先（30日後に物理削除）
/// </code>
/// キーはサーバー生成の 32 桁 16 進のみ受け付け、ユーザー入力をパスに結合しない（詳細設計書 9.1）。
/// </summary>
public sealed partial class LocalPhotoStore : IPhotoStore
{
    private readonly TimeProvider _time;

    public LocalPhotoStore(string rootPath, TimeProvider time)
    {
        _time = time;
        Root = Path.GetFullPath(rootPath);
        StagingDir = Path.Combine(Root, "staging");
        ActiveDir = Path.Combine(Root, "active");
        TrashDir = Path.Combine(Root, "trash");
        Directory.CreateDirectory(StagingDir);
        Directory.CreateDirectory(ActiveDir);
        Directory.CreateDirectory(TrashDir);
    }

    public string Root { get; }

    internal string StagingDir { get; }

    internal string ActiveDir { get; }

    internal string TrashDir { get; }

    public async Task<StagedPhoto> SaveToStagingAsync(Stream content, long maxBytes, CancellationToken cancellationToken = default)
    {
        var key = NewKey();
        var path = StagingPath(key);
        long total = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                    {
                        throw new PayloadTooLargeException($"写真は {maxBytes / 1024 / 1024}MB 以内にしてください。");
                    }

                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            if (total == 0)
            {
                throw new RequestValidationException("ファイルが空です。", code: "photo_invalid");
            }

            return new StagedPhoto(key, total, Convert.ToHexStringLower(hash.GetHashAndReset()));
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    public Stream OpenStaging(string storageKey)
        => new FileStream(StagingPath(storageKey), FileMode.Open, FileAccess.Read, FileShare.Read);

    public Task PromoteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var active = ActivePath(storageKey);
        if (!File.Exists(active))
        {
            File.Move(StagingPath(storageKey), active, overwrite: false);
        }

        return Task.CompletedTask;
    }

    public Stream? OpenActive(string storageKey)
    {
        var path = ActivePath(storageKey);
        return File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null;
    }

    public Task MoveToTrashAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        foreach (var source in new[] { ActivePath(storageKey), StagingPath(storageKey) })
        {
            if (File.Exists(source))
            {
                var target = TrashPath(storageKey);
                File.Move(source, target, overwrite: true);
                // trash の経過日数は退避した時点から数える
                File.SetLastWriteTimeUtc(target, _time.GetUtcNow().UtcDateTime);
            }
        }

        return Task.CompletedTask;
    }

    public void DiscardStaging(string storageKey) => TryDelete(StagingPath(storageKey));

    internal bool ExistsActive(string key) => File.Exists(ActivePath(key));

    internal bool ExistsStaging(string key) => File.Exists(StagingPath(key));

    /// <summary>キー形式のファイルだけを列挙する（その他のファイルには触れない）。</summary>
    internal static IEnumerable<FileInfo> EnumerateKeyed(string directory)
        => new DirectoryInfo(directory).EnumerateFiles().Where(f => KeyPattern().IsMatch(f.Name));

    internal static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string NewKey() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    private string StagingPath(string key) => Path.Combine(StagingDir, Validate(key));

    private string ActivePath(string key) => Path.Combine(ActiveDir, Validate(key));

    private string TrashPath(string key) => Path.Combine(TrashDir, Validate(key));

    private static string Validate(string key)
        => KeyPattern().IsMatch(key) ? key : throw new ArgumentException("不正なストレージキーです。", nameof(key));

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex KeyPattern();
}
