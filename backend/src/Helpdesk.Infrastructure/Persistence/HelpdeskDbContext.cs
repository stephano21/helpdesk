using System.Linq.Expressions;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Common;
using Helpdesk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Helpdesk.Infrastructure.Persistence;

/// <summary>
/// Contexto único para todas las empresas. El aislamiento se logra con un filtro global
/// sobre <c>CompanyId</c> aplicado automáticamente a cada entidad <see cref="ICompanyScoped"/>.
/// </summary>
public class HelpdeskDbContext(DbContextOptions<HelpdeskDbContext> options, ITenantContext tenant, ICurrentUser currentUser)
    : DbContext(options)
{
    private readonly ITenantContext _tenant = tenant;
    private readonly ICurrentUser _currentUser = currentUser;

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserCompany> UserCompanies => Set<UserCompany>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<AssetCategory> AssetCategories => Set<AssetCategory>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<AssetAssignment> AssetAssignments => Set<AssetAssignment>();
    public DbSet<AssetEvent> AssetEvents => Set<AssetEvent>();
    public DbSet<Acta> Actas => Set<Acta>();
    public DbSet<ActaItem> ActaItems => Set<ActaItem>();
    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketComment> TicketComments => Set<TicketComment>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();
    public DbSet<TicketCategory> TicketCategories => Set<TicketCategory>();
    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<InboundEmailAccount> InboundEmailAccounts => Set<InboundEmailAccount>();
    public DbSet<OutboundEmailSettings> OutboundEmailSettings => Set<OutboundEmailSettings>();
    public DbSet<ChatIntegration> ChatIntegrations => Set<ChatIntegration>();
    public DbSet<SavedSignature> SavedSignatures => Set<SavedSignature>();
    public DbSet<DigitalAssetType> DigitalAssetTypes => Set<DigitalAssetType>();
    public DbSet<DigitalAsset> DigitalAssets => Set<DigitalAsset>();
    public DbSet<DigitalAssetCredential> DigitalAssetCredentials => Set<DigitalAssetCredential>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<BackupRun> BackupRuns => Set<BackupRun>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.ApplyConfigurationsFromAssembly(typeof(HelpdeskDbContext).Assembly);

        // Postgres sólo acepta timestamptz con desfase 0. Cualquier fecha que llegue con la hora
        // local de la empresa (vencimientos de SLA) o desde un cliente externo se normaliza a UTC
        // aquí, en un solo lugar, en vez de recordarlo en cada punto de escritura.
        var toUtc = new ValueConverter<DateTimeOffset, DateTimeOffset>(
            value => value.ToUniversalTime(),
            value => value);
        var nullableToUtc = new ValueConverter<DateTimeOffset?, DateTimeOffset?>(
            value => value.HasValue ? value.Value.ToUniversalTime() : value,
            value => value);

        foreach (var entityType in b.Model.GetEntityTypes())
        foreach (var property in entityType.GetProperties())
        {
            if (property.ClrType == typeof(DateTimeOffset)) property.SetValueConverter(toUtc);
            else if (property.ClrType == typeof(DateTimeOffset?)) property.SetValueConverter(nullableToUtc);
        }

        foreach (var entityType in b.Model.GetEntityTypes())
        {
            var clr = entityType.ClrType;
            var isScoped = typeof(ICompanyScoped).IsAssignableFrom(clr);
            var isSoft = typeof(ISoftDeletable).IsAssignableFrom(clr);
            if (!isScoped && !isSoft) continue;

            var param = Expression.Parameter(clr, "e");
            Expression? predicate = null;

            if (isScoped)
            {
                // _tenant.BypassCompanyFilter || (Guid?)e.CompanyId == _tenant.CompanyId
                //
                // La comparación se hace entre nullables a propósito: EF evalúa cada acceso al
                // contexto por separado al extraer parámetros, así que leer .Value aquí reventaría
                // en cuanto no hubiera empresa activa (login, endpoints públicos). Con la igualdad
                // liftada, "sin empresa activa" simplemente no devuelve filas.
                var tenantProperty = Expression.Property(Expression.Constant(this), nameof(Tenant));
                var companyId = Expression.Convert(
                    Expression.Property(param, nameof(ICompanyScoped.CompanyId)),
                    typeof(Guid?));
                var current = Expression.Property(tenantProperty, nameof(ITenantContext.CompanyId));
                var bypass = Expression.Property(tenantProperty, nameof(ITenantContext.BypassCompanyFilter));

                predicate = Expression.OrElse(bypass, Expression.Equal(companyId, current));
            }

            if (isSoft)
            {
                var deletedAt = Expression.Property(param, nameof(ISoftDeletable.DeletedAt));
                var notDeleted = Expression.Equal(deletedAt, Expression.Constant(null, typeof(DateTimeOffset?)));
                predicate = predicate is null ? notDeleted : Expression.AndAlso(predicate, notDeleted);
            }

            entityType.SetQueryFilter(Expression.Lambda(predicate!, param));
        }
    }

    /// <summary>Expuesto para que el filtro global lo lea en tiempo de consulta.</summary>
    public ITenantContext Tenant => _tenant;

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        StampAuditFields();
        AssignCompanyOnNewEntities();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        StampAuditFields();
        AssignCompanyOnNewEntities();
        return base.SaveChanges();
    }

    private void StampAuditFields()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.CreatedByUserId ??= _currentUser.UserId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
                entry.Entity.UpdatedByUserId = _currentUser.UserId;
            }
        }
    }

    /// <summary>Rellena CompanyId con la empresa activa cuando el código no lo hizo explícitamente.</summary>
    private void AssignCompanyOnNewEntities()
    {
        if (_tenant.CompanyId is not { } companyId) return;
        foreach (var entry in ChangeTracker.Entries<ICompanyScoped>())
        {
            if (entry.State == EntityState.Added && entry.Entity.CompanyId == Guid.Empty)
                entry.Entity.CompanyId = companyId;
        }
    }
}
