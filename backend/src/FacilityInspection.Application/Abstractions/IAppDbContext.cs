using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Domain.Sites;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Abstractions;

/// <summary>
/// ユースケースから見た永続化。DI で全ユースケースが同じスコープの DbContext を共有する（基本設計書 11章）。
/// </summary>
public interface IAppDbContext
{
    DbSet<FactorySite> FactorySites { get; }

    DbSet<Location> Locations { get; }

    DbSet<Equipment> Equipments { get; }

    DbSet<Operator> Operators { get; }

    DbSet<InspectionTemplate> InspectionTemplates { get; }

    DbSet<InspectionTemplateItem> InspectionTemplateItems { get; }

    DbSet<InspectionSchedule> InspectionSchedules { get; }

    DbSet<Inspection> Inspections { get; }

    DbSet<InspectionResult> InspectionResults { get; }

    DbSet<InspectionPhoto> InspectionPhotos { get; }

    DbSet<AuditLog> AuditLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>明示的なトランザクション。Dispose までに Commit しなければロールバックされる。</summary>
    Task<IAppTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>トランザクション終了まで保持される排他ロック（PostgreSQL advisory lock）。</summary>
    Task AcquireTransactionLockAsync(AppLock lockKey, CancellationToken cancellationToken = default);

    /// <summary>エンティティを削除対象にする（未公開テンプレート項目など、物理削除が許される場合のみ）。</summary>
    void RemoveEntity(object entity);
}

public interface IAppTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);
}

public enum AppLock : long
{
    /// <summary>有効な MaintenanceManager の残数チェック（要件定義書 5.5）。</summary>
    ManagerRoster = 40_001,
}
