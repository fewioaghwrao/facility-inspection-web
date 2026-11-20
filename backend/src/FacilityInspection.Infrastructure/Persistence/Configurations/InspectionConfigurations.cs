using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Operators;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FacilityInspection.Infrastructure.Persistence.Configurations;

internal sealed class InspectionScheduleConfiguration : IEntityTypeConfiguration<InspectionSchedule>
{
    public void Configure(EntityTypeBuilder<InspectionSchedule> b)
    {
        b.ToTable("inspection_schedules");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Notes).HasMaxLength(InspectionSchedule.NotesMaxLength);

        b.HasOne<Equipment>().WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InspectionTemplate>().WithMany().HasForeignKey(x => x.InspectionTemplateId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Operator>().WithMany().HasForeignKey(x => x.AssignedOperatorId).OnDelete(DeleteBehavior.Restrict);

        // 同一設備・同一日の取消されていない予定は1件（要件定義書 5.1 / AC-02）
        b.HasIndex(x => new { x.EquipmentId, x.ScheduledDate })
            .IsUnique()
            .HasFilter("is_cancelled = false")
            .HasDatabaseName("ux_schedules_equipment_date_active");
        b.HasIndex(x => x.ScheduledDate);
        b.HasIndex(x => new { x.AssignedOperatorId, x.ScheduledDate });
    }
}

internal sealed class InspectionConfiguration : IEntityTypeConfiguration<Inspection>
{
    public void Configure(EntityTypeBuilder<Inspection> b)
    {
        b.ToTable("inspections", t =>
        {
            t.HasCheckConstraint("ck_inspections_revision", "revision >= 1");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Status).HasConversion<short>().HasDefaultValue(InspectionStatus.NotStarted).HasSentinel((InspectionStatus)0);
        b.Property(x => x.ReturnReason).HasMaxLength(Inspection.ReturnReasonMaxLength);
        b.Property(x => x.Revision).HasDefaultValue(1L).HasSentinel(0L).IsConcurrencyToken();
        b.Ignore(x => x.IsEditable);
        b.Ignore(x => x.AbnormalCount);

        b.HasOne<InspectionSchedule>().WithOne().HasForeignKey<Inspection>(x => x.InspectionScheduleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Operator>().WithMany().HasForeignKey(x => x.PerformedByOperatorId).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Results).WithOne().HasForeignKey(r => r.InspectionId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Results).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.HasIndex(x => x.InspectionScheduleId).IsUnique().HasDatabaseName("ux_inspections_schedule");
        b.HasIndex(x => x.Status);
        b.HasIndex(x => x.PerformedByOperatorId);
    }
}

internal sealed class InspectionResultConfiguration : IEntityTypeConfiguration<InspectionResult>
{
    public void Configure(EntityTypeBuilder<InspectionResult> b)
    {
        b.ToTable("inspection_results");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ItemName).HasMaxLength(InspectionResult.ItemNameMaxLength).IsRequired();
        b.Property(x => x.InputType).HasConversion<short>();
        b.Property(x => x.Unit).HasMaxLength(InspectionResult.UnitMaxLength);
        b.Property(x => x.TextValue).HasMaxLength(InspectionResult.TextMaxLength);
        b.Property(x => x.Comment).HasMaxLength(InspectionResult.CommentMaxLength);
        b.Ignore(x => x.HasValue);

        b.HasOne<InspectionTemplateItem>().WithMany().HasForeignKey(x => x.InspectionTemplateItemId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.InspectionId, x.InspectionTemplateItemId }).IsUnique().HasDatabaseName("ux_results_inspection_item");
        // 異常一覧（WEB-ADM-005）用
        b.HasIndex(x => x.InspectionId).HasFilter("is_abnormal = true").HasDatabaseName("ix_results_abnormal");
    }
}

internal sealed class InspectionPhotoConfiguration : IEntityTypeConfiguration<InspectionPhoto>
{
    public void Configure(EntityTypeBuilder<InspectionPhoto> b)
    {
        b.ToTable("inspection_photos", t =>
        {
            t.HasCheckConstraint("ck_inspection_photos_file_size", "file_size > 0");
            t.HasCheckConstraint("ck_inspection_photos_display_order", "display_order >= 0");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.StorageKey).HasMaxLength(InspectionPhoto.StorageKeyMaxLength).IsRequired();
        b.Property(x => x.OriginalFileName).HasMaxLength(InspectionPhoto.OriginalFileNameMaxLength);
        b.Property(x => x.ContentType).HasMaxLength(InspectionPhoto.ContentTypeMaxLength).IsRequired();
        b.Property(x => x.ContentHashSha256).HasMaxLength(InspectionPhoto.Sha256HexLength).IsFixedLength().IsRequired();
        b.Property(x => x.StorageState).HasConversion<string>().HasMaxLength(24).IsRequired();
        b.Property(x => x.Caption).HasMaxLength(InspectionPhoto.CaptionMaxLength);

        b.HasOne<Inspection>().WithMany().HasForeignKey(x => x.InspectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InspectionResult>().WithMany().HasForeignKey(x => x.InspectionResultId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => x.StorageKey).IsUnique().HasDatabaseName("ux_photos_storage_key");
        b.HasIndex(x => new { x.InspectionId, x.DisplayOrder });
        b.HasIndex(x => x.InspectionResultId);
        b.HasIndex(x => x.StorageState);
    }
}
