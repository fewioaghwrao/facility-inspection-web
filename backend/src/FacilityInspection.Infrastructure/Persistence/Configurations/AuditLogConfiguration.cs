using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Operators;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FacilityInspection.Infrastructure.Persistence.Configurations;

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("audit_logs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ActionType).HasConversion<short>();
        b.Property(x => x.EntityType).HasConversion<short>();
        b.Property(x => x.BeforeValue).HasColumnType("jsonb");
        b.Property(x => x.AfterValue).HasColumnType("jsonb");
        b.Property(x => x.Reason).HasMaxLength(AuditLog.ReasonMaxLength);
        b.Property(x => x.CorrelationId).HasMaxLength(AuditLog.CorrelationIdMaxLength);

        b.HasOne<Operator>().WithMany().HasForeignKey(x => x.OperatorId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => x.OccurredAtUtc).IsDescending().HasDatabaseName("ix_audit_logs_occurred_desc");
        b.HasIndex(x => x.OperatorId);
        b.HasIndex(x => x.ActionType);
        b.HasIndex(x => new { x.EntityType, x.EntityId });
    }
}
