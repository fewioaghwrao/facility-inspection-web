using FacilityInspection.Api.Security;
using FacilityInspection.Application.Photos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Net.Http.Headers;

namespace FacilityInspection.Api.Controllers;

/// <summary>写真の取得・削除（詳細設計書 9.2）。登録は POST /inspections/{id}/results/{resultId}/photos。</summary>
[ApiController]
[Route("api/v1/photos")]
[Authorize]
public sealed class PhotosController(PhotoService photos) : ControllerBase
{
    /// <summary>
    /// 認証付きの写真取得。親の点検を閲覧できる人（Manager／担当の Inspector）のみ。それ以外・未確定・削除済みは 404。
    /// </summary>
    [HttpGet("{id:guid}/content")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Content(Guid id, CancellationToken ct)
    {
        var photo = await photos.OpenAsync(id, ct);
        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        Response.Headers[HeaderNames.CacheControl] = "private, max-age=300";
        Response.Headers[HeaderNames.ContentSecurityPolicy] = "default-src 'none'; sandbox";
        return File(photo.Content, photo.ContentType, lastModified: null, entityTag: new EntityTagHeaderValue($"\"{photo.Sha256Hex}\""));
    }

    /// <summary>写真の削除（割当本人・実施中のみ）。点検の Revision を進める。ファイルは trash へ退避し30日後に消える。</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.InspectorOnly)]
    [Produces("application/json")]
    public Task<PhotoDeletedResponse> Delete(Guid id, [FromQuery, BindRequired] long expectedRevision, CancellationToken ct)
        => photos.DeleteAsync(id, expectedRevision, ct);
}
