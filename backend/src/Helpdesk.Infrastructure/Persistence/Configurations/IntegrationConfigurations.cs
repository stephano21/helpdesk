using Helpdesk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helpdesk.Infrastructure.Persistence.Configurations;

public class ApiKeyConfig : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> e)
    {
        e.ToTable("api_keys");
        e.Property(x => x.Name).HasMaxLength(120).IsRequired();
        e.Property(x => x.Prefix).HasMaxLength(20).IsRequired();
        e.Property(x => x.KeyHash).HasMaxLength(120).IsRequired();
        e.Property(x => x.Scopes).HasMaxLength(300);
        e.HasIndex(x => x.KeyHash).IsUnique();
        e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class WebhookSubscriptionConfig : IEntityTypeConfiguration<WebhookSubscription>
{
    public void Configure(EntityTypeBuilder<WebhookSubscription> e)
    {
        e.ToTable("webhook_subscriptions");
        e.Property(x => x.Name).HasMaxLength(120).IsRequired();
        e.Property(x => x.Url).HasMaxLength(500).IsRequired();
        e.Property(x => x.Secret).HasMaxLength(120);
        e.Property(x => x.Events).HasMaxLength(500);
        e.Property(x => x.LastError).HasMaxLength(1000);
    }
}

public class WebhookDeliveryConfig : IEntityTypeConfiguration<WebhookDelivery>
{
    public void Configure(EntityTypeBuilder<WebhookDelivery> e)
    {
        e.ToTable("webhook_deliveries");
        e.Property(x => x.Payload).HasColumnType("jsonb");
        e.Property(x => x.Error).HasMaxLength(2000);
        e.HasIndex(x => new { x.Succeeded, x.NextAttemptAt });
        e.HasOne(x => x.Subscription).WithMany().HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class InboundEmailAccountConfig : IEntityTypeConfiguration<InboundEmailAccount>
{
    public void Configure(EntityTypeBuilder<InboundEmailAccount> e)
    {
        e.ToTable("inbound_email_accounts");
        e.Property(x => x.Name).HasMaxLength(120).IsRequired();
        e.Property(x => x.EmailAddress).HasMaxLength(160).IsRequired();
        e.Property(x => x.Host).HasMaxLength(200).IsRequired();
        e.Property(x => x.Username).HasMaxLength(200).IsRequired();
        e.Property(x => x.PasswordEncrypted).HasMaxLength(1000);
        e.Property(x => x.Folder).HasMaxLength(120);
        e.Property(x => x.LastError).HasMaxLength(2000);
        e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class OutboundEmailSettingsConfig : IEntityTypeConfiguration<OutboundEmailSettings>
{
    public void Configure(EntityTypeBuilder<OutboundEmailSettings> e)
    {
        e.ToTable("outbound_email_settings");
        e.Property(x => x.Host).HasMaxLength(200);
        e.Property(x => x.Username).HasMaxLength(200);
        e.Property(x => x.PasswordEncrypted).HasMaxLength(1000);
        e.Property(x => x.FromAddress).HasMaxLength(160);
        e.Property(x => x.FromName).HasMaxLength(160);
        e.HasIndex(x => x.CompanyId).IsUnique();
    }
}

public class ChatIntegrationConfig : IEntityTypeConfiguration<ChatIntegration>
{
    public void Configure(EntityTypeBuilder<ChatIntegration> e)
    {
        e.ToTable("chat_integrations");
        e.Property(x => x.Name).HasMaxLength(120).IsRequired();
        e.Property(x => x.AccessTokenEncrypted).HasMaxLength(1000);
        e.Property(x => x.PhoneNumberId).HasMaxLength(60);
        e.Property(x => x.VerifyToken).HasMaxLength(120);
        e.Property(x => x.WebhookSlug).HasMaxLength(60).IsRequired();
        e.Property(x => x.LastError).HasMaxLength(2000);
        e.HasIndex(x => x.WebhookSlug).IsUnique();
        e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
    }
}
