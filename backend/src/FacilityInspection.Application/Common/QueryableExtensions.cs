using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Common;

public static class QueryableExtensions
{
    /// <summary>件数取得＋ページ取得をDB側で行う（フロントで切り出さない：詳細設計書 7.5）。</summary>
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> orderedQuery,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var total = await orderedQuery.CountAsync(cancellationToken);
        var items = await orderedQuery.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        return new PagedResult<T>(items, page.Page, page.PageSize, total, page.Sort!);
    }

    /// <summary>ソートキーのホワイトリスト適用。</summary>
    public static IQueryable<T> ApplySort<T>(
        this IQueryable<T> query,
        string sort,
        IReadOnlyDictionary<string, Func<IQueryable<T>, IOrderedQueryable<T>>> sorts)
        => sorts.TryGetValue(sort, out var apply)
            ? apply(query)
            : throw new RequestValidationException($"sort に指定できない値です: {sort}");
}
