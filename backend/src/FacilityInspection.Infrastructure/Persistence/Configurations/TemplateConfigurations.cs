using FacilityInspection.Domain.InspectionTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FacilityInspection.Infrastructure.Persistence.Configurations;

internal sealed class InspectionTemplateConfiguration : IEntityTypeConfiguration<InspectionTemplate>
{
    public void Configure(EntityTypeBuilder<InspectionTemplate> b)
    {
        b.ToTable("inspection_templates", t =>
        {
            t.HasCheckConstraint("ck_inspection_templates_version", "version >= 1");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TemplateCode).HasMaxLength(InspectionTemplate.TemplateCodeMaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(InspectionTemplate.NameMaxLength).IsRequired();
        b.Property(x => x.EquipmentType).HasConversion<short>();
        b.Ignore(x => x.IsPublished);
        b.Ignore(x => x.ActiveItems);

        b.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.InspectionTemplateId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.HasIndex(x => new { x.TemplateCode, x.Version }).IsUnique().HasDatabaseName("ux_template_code_version");
        // 1系列で有効版は1件（詳細設計書 4.7）
        b.HasIndex(x => x.TemplateCode).IsUnique().HasFilter("is_active = true").HasDatabaseName("ux_template_code_active");
        b.HasIndex(x => x.EquipmentType);
    }
}

internal sealed class InspectionTemplateItemConfiguration : IEntityTypeConfiguration<InspectionTemplateItem>
{
    public void Configure(EntityTypeBuilder<InspectionTemplateItem> b)
    {
        b.ToTable("inspection_template_items", t =>
        {
            t.HasCheckConstraint(
                "ck_template_items_min_le_max",
                "minimum_value IS NULL OR maximum_value IS NULL OR minimum_value <= maximum_value");
            t.HasCheckConstraint(
                "ck_template_items_threshold_numeric_only",
                "input_type = 3 OR (minimum_value IS NULL AND maximum_value IS NULL AND unit IS NULL)");
            t.HasCheckConstraint("ck_template_items_display_order", "display_order >= 0");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ItemName).HasMaxLength(InspectionTemplateItem.ItemNameMaxLength).IsRequired();
        b.Property(x => x.InputType).HasConversion<short>();
        b.Property(x => x.Unit).HasMaxLength(InspectionTemplateItem.UnitMaxLength);
        b.Property(x => x.Description).HasMaxLength(InspectionTemplateItem.DescriptionMaxLength);

        b.HasIndex(x => new { x.InspectionTemplateId, x.DisplayOrder }).IsUnique().HasDatabaseName("ux_template_items_order");
    }
}
