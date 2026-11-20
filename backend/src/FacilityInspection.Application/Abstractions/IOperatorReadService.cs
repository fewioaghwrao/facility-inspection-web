using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Operators;

namespace FacilityInspection.Application.Abstractions;

/// <summary>担当者の照会。Identity テーブル（ログインID・ロール・ロックアウト）と結合するため Infrastructure で実装する。</summary>
public interface IOperatorReadService
{
    Task<PagedResult<OperatorDto>> SearchAsync(OperatorQuery query, PageRequest page, CancellationToken cancellationToken = default);

    Task<OperatorDto?> GetAsync(Guid operatorId, CancellationToken cancellationToken = default);

    /// <summary>指定ロールの有効な担当者数。</summary>
    Task<int> CountActiveInRoleAsync(string roleName, Guid? excludingOperatorId, CancellationToken cancellationToken = default);
}
