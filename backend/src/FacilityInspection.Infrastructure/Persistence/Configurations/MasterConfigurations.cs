using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Domain.Sites;
using FacilityInspection.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FacilityInspection.Infrastructure.Persistence.Configurations;

internal sealed class FactorySiteConfiguration : IEntityTypeConfiguration<FactorySite>
{
    public void Configure(EntityTypeBuilder<FactorySite> b)
    {
        b.ToTable("factory_sites");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Code).HasMaxLength(FactorySite.CodeMaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(FactorySite.NameMaxLength).IsRequired();
        b.Property(x => x.Description).HasMaxLength(FactorySite.DescriptionMaxLength);
        b.HasIndex(x => x.Code).IsUnique().HasDatabaseName("ux_factory_sites_code");
    }
}

internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> b)
    {
        b.ToTable("locations");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Code).HasMaxLength(Location.CodeMaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(Location.NameMaxLength).IsRequired();
        b.Property(x => x.Floor).HasMaxLength(Location.FloorMaxLength);
        b.Property(x => x.Description).HasMaxLength(Location.DescriptionMaxLength);

        b.HasOne<FactorySite>().WithMany().HasForeignKey(x => x.FactorySiteId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.FactorySiteId, x.Code }).IsUnique().HasDatabaseName("ux_locations_site_code");
    }
}

internal sealed class EquipmentConfiguration : IEntityTypeConfiguration<Equipment>
{
    public void Configure(EntityTypeBuilder<Equipment> b)
    {
        b.ToTable("equipments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.EquipmentCode).HasMaxLength(Equipment.CodeMaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(Equipment.NameMaxLength).IsRequired();
        b.Property(x => x.EquipmentType).HasConversion<short>();
        b.Property(x => x.Manufacturer).HasMaxLength(Equipment.MakerFieldMaxLength);
        b.Property(x => x.ModelNumber).HasMaxLength(Equipment.MakerFieldMaxLength);
        b.Property(x => x.SerialNumber).HasMaxLength(Equipment.MakerFieldMaxLength);
        b.Property(x => x.Status).HasConversion<short>().HasDefaultValue(EquipmentStatus.InService).HasSentinel((EquipmentStatus)0);
        b.Property(x => x.Notes).HasMaxLength(Equipment.NotesMaxLength);
        b.Ignore(x => x.IsSchedulable);

        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.EquipmentCode).IsUnique().HasDatabaseName("ux_equipments_code");
        b.HasIndex(x => x.EquipmentType);
        b.HasIndex(x => x.Status);
    }
}

internal sealed class OperatorConfiguration : IEntityTypeConfiguration<Operator>
{
    public void Configure(EntityTypeBuilder<Operator> b)
    {
        b.ToTable("operators");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.DisplayName).HasMaxLength(Operator.DisplayNameMaxLength).IsRequired();

        // 認証主体（AspNetUsers）と1対1
        b.HasOne<ApplicationUser>().WithOne().HasForeignKey<Operator>(x => x.AuthUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.AuthUserId).IsUnique().HasDatabaseName("ux_operators_auth_user");
    }
}
