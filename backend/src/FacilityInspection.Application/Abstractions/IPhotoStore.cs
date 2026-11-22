namespace FacilityInspection.Application.Abstractions;

/// <summary>
/// 写真の非公開ストレージ（詳細設計書 8章 / 9章）。Web 公開ディレクトリの外に置き、
/// クライアントにはパスを渡さない。キーはサーバーが生成するランダム値のみを受け付ける。
/// </summary>
public interface IPhotoStore
{
    /// <summary>
    /// staging に保存しながら SHA-256 とサイズを計算する。<paramref name="maxBytes"/> を超えたら保存を破棄して
    /// <see cref="Common.PayloadTooLargeException"/> を投げる。
    /// </summary>
    Task<StagedPhoto> SaveToStagingAsync(Stream content, long maxBytes, CancellationToken cancellationToken = default);

    /// <summary>staging のファイルを読み取り用に開く（画像検査用）。</summary>
    Stream OpenStaging(string storageKey);

    /// <summary>staging → active へ確定する（同一ボリューム内の移動）。既に active にあれば何もしない。</summary>
    Task PromoteAsync(string storageKey, CancellationToken cancellationToken = default);

    /// <summary>active のファイルを開く。存在しなければ null。</summary>
    Stream? OpenActive(string storageKey);

    /// <summary>staging / active から trash へ退避する（存在しなければ何もしない）。物理削除は整理ジョブが30日後に行う。</summary>
    Task MoveToTrashAsync(string storageKey, CancellationToken cancellationToken = default);

    /// <summary>未登録の staging ファイルを破棄する（検証エラー・保存失敗時）。</summary>
    void DiscardStaging(string storageKey);
}

public sealed record StagedPhoto(string StorageKey, long FileSize, string Sha256Hex);
