using FacilityInspection.Domain.Inspections;

namespace FacilityInspection.Application.Photos;

/// <param name="FileName">元のファイル名（表示専用。パスには使わない）。</param>
/// <param name="CapturedAtUtc">撮影日時（未指定ならアップロード日時）。</param>
public sealed record PhotoUploadCommand(
    long ExpectedRevision,
    Stream Content,
    string? FileName,
    string? Caption,
    DateTimeOffset? CapturedAtUtc);

/// <param name="StorageState">通常は Ready。ファイル確定に失敗した場合は Staging のまま返り、整理ジョブが確定させる。</param>
public sealed record PhotoUploadedResponse(
    Guid PhotoId,
    Guid InspectionId,
    Guid InspectionResultId,
    long Revision,
    PhotoStorageState StorageState,
    string ContentType,
    long FileSize,
    int Width,
    int Height,
    string ContentUrl);

public sealed record PhotoDeletedResponse(Guid PhotoId, Guid InspectionId, long Revision);

/// <summary>写真の本体（呼び出し側が Dispose する）。</summary>
public sealed record PhotoContent(Stream Content, string ContentType, long FileSize, string Sha256Hex);
