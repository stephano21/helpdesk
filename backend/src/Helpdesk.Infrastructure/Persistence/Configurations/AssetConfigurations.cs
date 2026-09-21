using Helpdesk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helpdesk.Infrastructure.Persistence.Configurations;

public class AssetCategoryConfig : IEntityTypeConfiguration<AssetCategory>
{
    public void Configure(EntityTypeBuilder<AssetCategory> e)
    {
        e.ToTable("asset_categories");
        e.Property(x => x.Name).HasMaxLength(80).IsRequired();
        e.Property(x => x.Code).HasMaxLength(20).IsRequired();
        e.Property(x => x.Icon).HasMaxLength(40);
        e.HasIndex(x => x.Code).IsUnique();
    }
}

public class AssetConfig : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> e)
    {
        e.ToTable("assets");
        e.Property(x => x.AssetTag).HasMaxLength(40).IsRequired();
        e.Property(x => x.Name).HasMaxLength(160).IsRequired();
        e.Property(x => x.Brand).HasMaxLength(80);
        e.Property(x => x.Model).HasMaxLength(120);
        e.Property(x => x.SerialNumber).HasMaxLength(120);
        e.Property(x => x.Characteristics).HasMaxLength(500);
        e.Property(x => x.Storage).HasMaxLength(120);
        e.Property(x => x.MacAddress).HasMaxLength(40);
        e.Property(x => x.ImeiOrPhoneNumber).HasMaxLength(60);
        e.Property(x => x.Currency).HasMaxLength(3);
        e.Property(x => x.Notes).HasMaxLength(2000);
        e.Property(x => x.PurchaseCost).HasPrecision(14, 2);

        e.HasIndex(x => new { x.CompanyId, x.AssetTag }).IsUnique();
        // Un mismo número de serie no puede repetirse dentro de una empresa (los nulos sí).
        e.HasIndex(x => new { x.CompanyId, x.SerialNumber }).IsUnique()
            .HasFilter("\"SerialNumber\" IS NOT NULL AND \"DeletedAt\" IS NULL");
        e.HasIndex(x => new { x.CompanyId, x.Status });

        e.HasOne(x => x.Company).WithMany(c => c.Assets).HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.CurrentAssignment).WithMany().HasForeignKey(x => x.CurrentAssignmentId).OnDelete(DeleteBehavior.SetNull);
        // Restrict y no SetNull: borrar una ubicación con equipos dentro debe fallar, no dejarlos sin sitio en silencio.
        e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class LocationConfig : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> e)
    {
        e.ToTable("locations");
        e.Property(x => x.Name).HasMaxLength(160).IsRequired();
        e.Property(x => x.Description).HasMaxLength(500);

        // El nombre es el identificador que usa la gente —«Sala de reuniones»—, así que no puede
        // repetirse dentro de la empresa: dos filas iguales devolverían el problema que esto resuelve.
        e.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL");

        e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.ResponsibleEmployee).WithMany().HasForeignKey(x => x.ResponsibleEmployeeId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class AssetAssignmentConfig : IEntityTypeConfiguration<AssetAssignment>
{
    public void Configure(EntityTypeBuilder<AssetAssignment> e)
    {
        e.Property(x => x.Notes).HasMaxLength(1000);
        e.Property(x => x.ReturnNotes).HasMaxLength(1000);
        e.HasIndex(x => new { x.AssetId, x.Status });
        e.HasIndex(x => new { x.EmployeeId, x.Status });
        e.HasIndex(x => new { x.LocationId, x.Status });
        e.Ignore(x => x.Kind);

        // La regla del modelo: toda tenencia tiene exactamente un custodio. Vive en la base y no
        // sólo en el servicio, porque una carga por SQL también tiene que respetarla.
        e.ToTable("asset_assignments", t => t.HasCheckConstraint(
            "ck_asset_assignments_un_custodio",
            "(\"EmployeeId\" IS NOT NULL) <> (\"LocationId\" IS NOT NULL)"));

        e.HasOne(x => x.Asset).WithMany(a => a.Assignments).HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Employee).WithMany(p => p.Assignments).HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Location).WithMany(l => l.Assignments).HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.ResponsibleEmployee).WithMany().HasForeignKey(x => x.ResponsibleEmployeeId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.DeliveryActa).WithMany().HasForeignKey(x => x.DeliveryActaId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.ReturnActa).WithMany().HasForeignKey(x => x.ReturnActaId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class AssetEventConfig : IEntityTypeConfiguration<AssetEvent>
{
    public void Configure(EntityTypeBuilder<AssetEvent> e)
    {
        e.ToTable("asset_events");
        e.Property(x => x.Description).HasMaxLength(500).IsRequired();
        e.Property(x => x.PerformedBy).HasMaxLength(160);
        e.Property(x => x.Data).HasColumnType("jsonb");
        e.HasIndex(x => new { x.AssetId, x.OccurredAt });
        e.HasOne(x => x.Asset).WithMany(a => a.Events).HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ActaConfig : IEntityTypeConfiguration<Acta>
{
    public void Configure(EntityTypeBuilder<Acta> e)
    {
        e.ToTable("actas");
        e.Property(x => x.Number).HasMaxLength(40).IsRequired();
        e.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        e.HasIndex(x => new { x.CompanyId, x.Type, x.Status });
        e.Property(x => x.City).HasMaxLength(80);
        e.Property(x => x.EmitterName).HasMaxLength(160).IsRequired();
        e.Property(x => x.EmitterPosition).HasMaxLength(120);
        e.Property(x => x.ReceiverName).HasMaxLength(160).IsRequired();
        e.Property(x => x.ReceiverPosition).HasMaxLength(120);
        e.Property(x => x.LocationName).HasMaxLength(160);
        e.Property(x => x.Observations).HasMaxLength(2000);
        e.Property(x => x.DeclarationText).HasMaxLength(2000);
        e.Property(x => x.Title).HasMaxLength(200);
        e.Property(x => x.VoidReason).HasMaxLength(500);
        e.Ignore(x => x.IsFullySigned);
        e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.EmitterEmployee).WithMany().HasForeignKey(x => x.EmitterEmployeeId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.ReceiverEmployee).WithMany().HasForeignKey(x => x.ReceiverEmployeeId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.SetNull);

        // Restrict: el acta anulada es la prueba de por qué existe la nueva, así que no se borra
        // por debajo. Las actas no se borran nunca, pero la regla queda dicha en el esquema.
        e.HasOne(x => x.ReplacesActa).WithMany().HasForeignKey(x => x.ReplacesActaId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => x.ReplacesActaId);
    }
}

public class ActaItemConfig : IEntityTypeConfiguration<ActaItem>
{
    public void Configure(EntityTypeBuilder<ActaItem> e)
    {
        e.ToTable("acta_items");
        e.Property(x => x.EmitterLabel).HasMaxLength(160);
        e.Property(x => x.ReceiverLabel).HasMaxLength(160);
        e.Property(x => x.AssetType).HasMaxLength(80);
        e.Property(x => x.Characteristics).HasMaxLength(500);
        e.Property(x => x.Storage).HasMaxLength(120);
        e.Property(x => x.SerialNumber).HasMaxLength(120);
        e.Property(x => x.Condition).HasMaxLength(40);
        e.Property(x => x.AssetTag).HasMaxLength(40);
        e.HasOne(x => x.Acta).WithMany(a => a.Items).HasForeignKey(x => x.ActaId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class NumberSequenceConfig : IEntityTypeConfiguration<NumberSequence>
{
    public void Configure(EntityTypeBuilder<NumberSequence> e)
    {
        e.ToTable("number_sequences");
        e.Property(x => x.Scope).HasMaxLength(60).IsRequired();
        e.HasIndex(x => new { x.CompanyId, x.Scope }).IsUnique();
    }
}
