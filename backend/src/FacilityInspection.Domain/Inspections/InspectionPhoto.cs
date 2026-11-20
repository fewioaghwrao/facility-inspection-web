using FacilityInspection.Domain.Common;

namespace FacilityInspection.Domain.Inspections;

/// <summary>写真メタデータ。本体は非公開ストレージに StorageKey で保存し、パスはクライアントへ渡さない。</summary>
public sealed class InspectionPhoto : EntityBase
{
    public const int StorageKeyMaxLength = 255;
    public const int OriginalFileNameMaxLength = 255;
    public const int ContentTypeMaxLength = 100;
    public const int CaptionMaxLength = 200;
    public const int Sha256HexLength = 64;

    private InspectionPhoto()
    {
        StorageKey = null!;
        ContentType = null!;
        ContentHashSha256 = null!;
    }

    public InspectionPhoto(
        Guid id,
        Guid inspectionId,
        Guid inspectionResultId,
        string storageKey,
        string? originalFileName,
        string contentType,
        long fileSize,
        string contentHashSha256,
        string? caption,
        int displayOrder,
        DateTimeOffset capturedAtUtc,
        DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        InspectionId = Guard.NotEmpty(inspectionId, nameof(InspectionId));
        InspectionResultId = Guard.NotEmpty(inspectionResultId, nameof(InspectionResultId));
        StorageKey = Guard.Required(storageKey, StorageKeyMaxLength, nameof(StorageKey));
        OriginalFileName = Guard.Optional(originalFileName, OriginalFileNameMaxLength, "ファイル名");
        ContentType = Guard.Required(contentType, ContentTypeMaxLength, nameof(ContentType));
        if (fileSize <= 0)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "ファイルサイズが不正です。");
        }

        FileSize = fileSize;
        if (contentHashSha256 is not { Length: Sha256HexLength } || !contentHashSha256.All(Uri.IsHexDigit))
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "SHA-256 ハッシュが不正です。");
        }

        ContentHashSha256 = contentHashSha256.ToLowerInvariant();
        Caption = Guard.Optional(caption, CaptionMaxLength, "キャプション");
        DisplayOrder = Guard.NonNegative(displayOrder, "表示順");
        CapturedAtUtc = Guard.Utc(capturedAtUtc);
        StorageState = PhotoStorageState.Staging;
    }

    public Guid InspectionId { get; private set; }

    /// <summary>旧データ移行用に NULL 許容。新規登録では必須。</summary>
    public Guid? InspectionResultId { get; private set; }

    public string StorageKey { get; private set; }

    public string? OriginalFileName { get; private set; }

    public string ContentType { get; private set; }

    public long FileSize { get; private set; }

    public string ContentHashSha256 { get; private set; }

    public PhotoStorageState StorageState { get; private set; }

    public string? Caption { get; private set; }

    public int DisplayOrder { get; private set; }

    public DateTimeOffset CapturedAtUtc { get; private set; }

    public void MarkReady(DateTimeOffset nowUtc)
    {
        if (StorageState != PhotoStorageState.Staging)
        {
            throw new InvalidStateTransitionException("ステージング中の写真のみ確定できます。");
        }

        StorageState = PhotoStorageState.Ready;
        Touch(nowUtc);
    }

    public void MarkPendingDelete(DateTimeOffset nowUtc)
    {
        if (StorageState == PhotoStorageState.PendingDelete)
        {
            return;
        }

        StorageState = PhotoStorageState.PendingDelete;
        Touch(nowUtc);
    }
}
