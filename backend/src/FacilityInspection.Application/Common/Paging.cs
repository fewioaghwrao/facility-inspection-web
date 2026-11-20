namespace FacilityInspection.Application.Common;

/// <summary>サーバーサイドページング（最大100件）。</summary>
public sealed record PageRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Sort = null)
{
    public const int DefaultPageSize = 5;
    public const int MaxPageSize = 100;

    public PageRequest Normalize(IReadOnlySet<string> allowedSorts, string defaultSort)
    {
        if (Page < 1 || PageSize < 1 || PageSize > MaxPageSize)
        {
            throw new RequestValidationException($"page は1以上、pageSize は1～{MaxPageSize}で指定してください。");
        }

        var sort = string.IsNullOrWhiteSpace(Sort) ? defaultSort : Sort;
        if (!allowedSorts.Contains(sort))
        {
            throw new RequestValidationException($"sort に指定できない値です: {sort}");
        }

        return this with { Sort = sort };
    }

    public int Skip => (Page - 1) * PageSize;
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, string Sort);
