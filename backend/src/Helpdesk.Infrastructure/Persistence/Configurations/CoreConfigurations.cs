using Helpdesk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helpdesk.Infrastructure.Persistence.Configurations;

public class CompanyConfig : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> e)
    {
        e.ToTable("companies");
        e.Property(x => x.Code).HasMaxLength(10).IsRequired();
        e.HasIndex(x => x.Code).IsUnique();
        e.Property(x => x.Name).HasMaxLength(160).IsRequired();
        e.Property(x => x.LegalName).HasMaxLength(200);
        e.Property(x => x.TaxId).HasMaxLength(20);
        e.Property(x => x.City).HasMaxLength(80);
        e.Property(x => x.TimeZoneId).HasMaxLength(60);
        e.Property(x => x.PrimaryColor).HasMaxLength(9);
        e.Property(x => x.TitleColor).HasMaxLength(9);
        e.Property(x => x.ItDepartmentName).HasMaxLength(160);
        e.Property(x => x.ActaDeliveryPrefix).HasMaxLength(20);
        e.Property(x => x.ActaReturnPrefix).HasMaxLength(20);
        e.Property(x => x.TicketPrefix).HasMaxLength(20);
        e.Property(x => x.DeliveryDeclaration).HasMaxLength(2000);
        e.Property(x => x.ReturnDeclaration).HasMaxLength(2000);
        e.Property(x => x.DeliveryTitle).HasMaxLength(200);
        e.Property(x => x.ReturnTitle).HasMaxLength(200);
    }
}

public class UserConfig : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> e)
    {
        e.ToTable("users");
        e.Property(x => x.Email).HasMaxLength(160).IsRequired();
        e.HasIndex(x => x.Email).IsUnique();
        e.Property(x => x.FullName).HasMaxLength(160).IsRequired();
        e.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
    }
}

public class UserCompanyConfig : IEntityTypeConfiguration<UserCompany>
{
    public void Configure(EntityTypeBuilder<UserCompany> e)
    {
        e.ToTable("user_companies");
        e.HasIndex(x => new { x.UserId, x.CompanyId }).IsUnique();
        e.HasOne(x => x.User).WithMany(u => u.Companies).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Company).WithMany(c => c.Users).HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class RefreshTokenConfig : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> e)
    {
        e.ToTable("refresh_tokens");
        e.Property(x => x.TokenHash).HasMaxLength(200).IsRequired();
        e.HasIndex(x => x.TokenHash);
        e.Ignore(x => x.IsActive);
        e.HasOne(x => x.User).WithMany(u => u.RefreshTokens).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class EmployeeConfig : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> e)
    {
        e.ToTable("employees");
        e.Property(x => x.FullName).HasMaxLength(160).IsRequired();
        e.Property(x => x.Code).HasMaxLength(40);
        e.Property(x => x.DocumentId).HasMaxLength(30);
        e.Property(x => x.Position).HasMaxLength(120);
        e.Property(x => x.Department).HasMaxLength(120);
        e.Property(x => x.Email).HasMaxLength(160);
        e.Property(x => x.Phone).HasMaxLength(40);
        e.Property(x => x.Location).HasMaxLength(160);
        e.HasIndex(x => new { x.CompanyId, x.DocumentId });
        // Para responder «¿dónde más del grupo está esta persona?» sin recorrer las empresas.
        e.HasIndex(x => x.GroupPersonId);
        e.HasIndex(x => new { x.CompanyId, x.Email });
        e.HasOne(x => x.Company).WithMany(c => c.Employees).HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class AuditLogConfig : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> e)
    {
        e.ToTable("audit_logs");
        e.Property(x => x.Action).HasMaxLength(80).IsRequired();
        e.Property(x => x.EntityType).HasMaxLength(80).IsRequired();
        e.Property(x => x.UserName).HasMaxLength(160);
        e.Property(x => x.IpAddress).HasMaxLength(64);
        e.Property(x => x.Data).HasColumnType("jsonb");
        e.HasIndex(x => new { x.CompanyId, x.CreatedAt });
        e.HasIndex(x => new { x.EntityType, x.EntityId });
    }
}

public class SavedSignatureConfig : IEntityTypeConfiguration<SavedSignature>
{
    public void Configure(EntityTypeBuilder<SavedSignature> e)
    {
        e.ToTable("saved_signatures");
        e.Property(x => x.Name).HasMaxLength(160).IsRequired();
        e.Property(x => x.Position).HasMaxLength(120);
        e.Property(x => x.ImagePath).HasMaxLength(500).IsRequired();
        e.HasIndex(x => new { x.CompanyId, x.IsActive });
        e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.OwnerUser).WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class BackupRunConfig : IEntityTypeConfiguration<BackupRun>
{
    public void Configure(EntityTypeBuilder<BackupRun> e)
    {
        e.ToTable("backup_runs");
        e.Property(x => x.FileName).HasMaxLength(160).IsRequired();
        e.Property(x => x.StoragePath).HasMaxLength(500);
        e.Property(x => x.RequestedByName).HasMaxLength(160);
        e.Property(x => x.Error).HasMaxLength(500);
        e.HasIndex(x => x.StartedAt);
        e.HasIndex(x => x.Status);
    }
}

