namespace FacilityInspection.Application.Common;

/// <summary>PATCH .../active の本文。</summary>
public sealed record SetActiveRequest(bool IsActive);

/// <summary>一覧APIの共通クエリ。</summary>
public abstract class ListQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 20;

    public string? Sort { get; init; }

    public PageRequest ToPageRequest(IReadOnlySet<string> allowedSorts, string defaultSort)
        => new PageRequest(Page, PageSize, Sort).Normalize(allowedSorts, defaultSort);
}

internal static class Text
{
    public static string? Keyword(string? q) => string.IsNullOrWhiteSpace(q) ? null : q.Trim();

    public static string NormalizeCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();
}
