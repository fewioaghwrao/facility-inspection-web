namespace FacilityInspection.Application.Photos;

/// <summary>写真の受付上限（DEC-02：実運用・VPS 容量から調整する。設定キー Storage:*）。</summary>
public sealed class PhotoPolicy
{
    /// <summary>1枚の最大バイト数。Nginx の client_max_body_size もこれ以上にする。</summary>
    public long MaxUploadBytes { get; init; } = 10 * 1024 * 1024;

    /// <summary>1枚の最大画素数（圧縮爆弾対策）。</summary>
    public long MaxPixels { get; init; } = 40_000_000;

    /// <summary>縦横それぞれの最大ピクセル数。</summary>
    public int MaxDimension { get; init; } = 12_000;

    /// <summary>1項目あたりの最大枚数。</summary>
    public int MaxPhotosPerResult { get; init; } = 10;
}

public static class PhotoErrorCodes
{
    public const string PhotoInvalid = "photo_invalid";
    public const string PhotoDuplicate = "photo_duplicate";
    public const string PhotoLimitExceeded = "photo_limit_exceeded";
    public const string PhotosNotReady = "photos_not_ready";
}
