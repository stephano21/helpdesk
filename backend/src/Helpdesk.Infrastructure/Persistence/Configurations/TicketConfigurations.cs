using Helpdesk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helpdesk.Infrastructure.Persistence.Configurations;

public class TicketCategoryConfig : IEntityTypeConfiguration<TicketCategory>
{
    public void Configure(EntityTypeBuilder<TicketCategory> e)
    {
        e.ToTable("ticket_categories");
        e.Property(x => x.Name).HasMaxLength(120).IsRequired();
        e.Property(x => x.Description).HasMaxLength(500);
        e.Property(x => x.Color).HasMaxLength(9);
        e.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
        e.HasOne(x => x.SlaPolicy).WithMany().HasForeignKey(x => x.SlaPolicyId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class SlaPolicyConfig : IEntityTypeConfiguration<SlaPolicy>
{
    public void Configure(EntityTypeBuilder<SlaPolicy> e)
    {
        e.ToTable("sla_policies");
        e.Property(x => x.Name).HasMaxLength(120).IsRequired();
        e.Property(x => x.BusinessDays).HasMaxLength(20);
        e.HasIndex(x => new { x.CompanyId, x.Priority });
    }
}

public class TicketConfig : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> e)
    {
        e.ToTable("tickets");
        e.Property(x => x.Number).HasMaxLength(40).IsRequired();
        e.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        e.HasIndex(x => new { x.CompanyId, x.Status, x.Priority });
        e.HasIndex(x => new { x.CompanyId, x.AssignedToUserId });
        e.HasIndex(x => x.ExternalThreadId);
        e.Property(x => x.Subject).HasMaxLength(250).IsRequired();
        e.Property(x => x.RequesterName).HasMaxLength(160);
        e.Property(x => x.RequesterEmail).HasMaxLength(160);
        e.Property(x => x.RequesterPhone).HasMaxLength(40);
        e.Property(x => x.ExternalRef).HasMaxLength(250);
        e.Property(x => x.ExternalThreadId).HasMaxLength(250);
        e.Property(x => x.Tags).HasMaxLength(500);
        e.Property(x => x.Resolution).HasMaxLength(4000);

        e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.RequesterEmployee).WithMany().HasForeignKey(x => x.RequesterEmployeeId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.AssignedToUser).WithMany().HasForeignKey(x => x.AssignedToUserId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.SlaPolicy).WithMany().HasForeignKey(x => x.SlaPolicyId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class TicketCommentConfig : IEntityTypeConfiguration<TicketComment>
{
    public void Configure(EntityTypeBuilder<TicketComment> e)
    {
        e.ToTable("ticket_comments");
        e.Property(x => x.AuthorName).HasMaxLength(160);
        e.Property(x => x.AuthorEmail).HasMaxLength(160);
        e.Property(x => x.ExternalRef).HasMaxLength(250);
        e.HasIndex(x => new { x.TicketId, x.CreatedAt });
        e.HasOne(x => x.Ticket).WithMany(t => t.Comments).HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.AuthorUser).WithMany().HasForeignKey(x => x.AuthorUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class TicketEventConfig : IEntityTypeConfiguration<TicketEvent>
{
    public void Configure(EntityTypeBuilder<TicketEvent> e)
    {
        e.ToTable("ticket_events");
        e.Property(x => x.Type).HasMaxLength(60).IsRequired();
        e.Property(x => x.Description).HasMaxLength(500);
        e.Property(x => x.OldValue).HasMaxLength(250);
        e.Property(x => x.NewValue).HasMaxLength(250);
        e.Property(x => x.PerformedBy).HasMaxLength(160);
        e.HasOne(x => x.Ticket).WithMany(t => t.Events).HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AttachmentConfig : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> e)
    {
        e.ToTable("attachments");
        e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
        e.Property(x => x.ContentType).HasMaxLength(120);
        e.Property(x => x.StoragePath).HasMaxLength(500).IsRequired();
        e.HasIndex(x => x.TicketId);
        e.HasIndex(x => x.ActaId);
        e.HasOne<Ticket>().WithMany(t => t.Attachments).HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<TicketComment>().WithMany(c => c.Attachments).HasForeignKey(x => x.TicketCommentId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Acta>().WithMany().HasForeignKey(x => x.ActaId).OnDelete(DeleteBehavior.Cascade);
    }
}
