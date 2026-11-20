using FacilityInspection.Application.Abstractions;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Domain.Sites;
using FacilityInspection.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Infrastructure.Persistence;

/// <summary>
/// 業務11テーブル＋Identity を1つの Migration 履歴で管理する（詳細設計書 5.1）。
/// テーブル・列・制約名は snake_case に統一する。
/// </summary>
public sealed class InspectionDbContext(DbContextOptions<InspectionDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IAppDbContext
{
    public DbSet<FactorySite> FactorySites => Set<FactorySite>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<Equipment> Equipments => Set<Equipment>();

    public DbSet<Operator> Operators => Set<Operator>();

    public DbSet<InspectionTemplate> InspectionTemplates => Set<InspectionTemplate>();

    public DbSet<InspectionTemplateItem> InspectionTemplateItems => Set<InspectionTemplateItem>();

    public DbSet<InspectionSchedule> InspectionSchedules => Set<InspectionSchedule>();

    public DbSet<Inspection> Inspections => Set<Inspection>();

    public DbSet<InspectionResult> InspectionResults => Set<InspectionResult>();

    public DbSet<InspectionPhoto> InspectionPhotos => Set<InspectionPhoto>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    async Task<IAppTransaction> IAppDbContext.BeginTransactionAsync(CancellationToken cancellationToken)
        => new EfTransaction(await Database.BeginTransactionAsync(cancellationToken));

    async Task IAppDbContext.AcquireTransactionLockAsync(AppLock lockKey, CancellationToken cancellationToken)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("advisory lock はトランザクション内で取得してください。");
        }

        await Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [(long)lockKey], cancellationToken);
    }

    void IAppDbContext.RemoveEntity(object entity) => Remove(entity);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(InspectionDbContext).Assembly);
        SnakeCaseNaming.Apply(builder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // numeric(18,4) を decimal の既定にする
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
    }
}

internal sealed class EfTransaction(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction inner) : IAppTransaction
{
    public Task CommitAsync(CancellationToken cancellationToken = default) => inner.CommitAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
