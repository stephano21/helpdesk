using Helpdesk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helpdesk.Infrastructure.Persistence.Configurations;

public class DigitalAssetTypeConfig : IEntityTypeConfiguration<DigitalAssetType>
{
    public void Configure(EntityTypeBuilder<DigitalAssetType> e)
    {
        e.ToTable("digital_asset_types");
        e.Property(x => x.Code).HasMaxLength(20).IsRequired();
        e.Property(x => x.Name).HasMaxLength(80).IsRequired();
        e.Property(x => x.Icon).HasMaxLength(40);
        e.Property(x => x.IdentifierLabel).HasMaxLength(60);
        e.HasIndex(x => x.Code).IsUnique();
    }
}

public class DigitalAssetConfig : IEntityTypeConfiguration<DigitalAsset>
{
    public void Configure(EntityTypeBuilder<DigitalAsset> e)
    {
        e.ToTable("digital_assets");
        e.Property(x => x.Name).HasMaxLength(200).IsRequired();
        e.Property(x => x.Identifier).HasMaxLength(250);
        e.Property(x => x.Url).HasMaxLength(500);
        e.Property(x => x.Provider).HasMaxLength(80);
        e.Property(x => x.Region).HasMaxLength(60);
        e.Property(x => x.Currency).HasMaxLength(3);
        e.Property(x => x.PaymentMethod).HasMaxLength(120);
        e.Property(x => x.Notes).HasMaxLength(4000);
        e.Property(x => x.Cost).HasPrecision(14, 2);
        e.Property(x => x.Attributes).HasColumnType("jsonb");
        e.Property(x => x.Path).HasMaxLength(2000);
        e.Property(x => x.SearchText).HasMaxLength(4000);

        e.HasIndex(x => new { x.CompanyId, x.ParentId });
        e.HasIndex(x => new { x.CompanyId, x.TypeId });
        e.HasIndex(x => x.SearchText);
        e.HasIndex(x => new { x.CompanyId, x.RenewsAt });

        e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Type).WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.OwnerEmployee).WithMany().HasForeignKey(x => x.OwnerEmployeeId).OnDelete(DeleteBehavior.SetNull);

        // Borrar un nodo arrastra su rama completa; la API pide confirmación antes.
        e.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class DigitalAssetCredentialConfig : IEntityTypeConfiguration<DigitalAssetCredential>
{
    public void Configure(EntityTypeBuilder<DigitalAssetCredential> e)
    {
        e.ToTable("digital_asset_credentials");
        e.Property(x => x.Label).HasMaxLength(160).IsRequired();
        e.Property(x => x.Username).HasMaxLength(200);
        e.Property(x => x.SecretEncrypted).HasMaxLength(4000);
        e.Property(x => x.Url).HasMaxLength(500);
        e.Property(x => x.Notes).HasMaxLength(2000);
        e.Property(x => x.TwoFactorNotes).HasMaxLength(500);
        e.Property(x => x.LastRevealedBy).HasMaxLength(160);
        e.HasIndex(x => x.AssetId);
        e.HasOne(x => x.Asset).WithMany(a => a.Credentials).HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
    }
}
