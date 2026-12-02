using Helpdesk.Domain.Abstractions;
using Helpdesk.Infrastructure.Multitenancy;
using Helpdesk.Infrastructure.Options;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Helpdesk.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Amazon;
using Amazon.S3;
using QuestPDF.Infrastructure;

namespace Helpdesk.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddHelpdeskInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<AppOptions>(configuration.GetSection(AppOptions.SectionName));

        // QuestPDF Community: gratuita para empresas con facturación anual menor a 1M USD.
        QuestPDF.Settings.License = LicenseType.Community;

        services.AddScoped<ITenantContext, TenantContext>();

        services.AddDbContext<HelpdeskDbContext>((sp, options) =>
        {
            options.UseNpgsql(
                configuration.GetConnectionString("Default"),
                npgsql => npgsql.MigrationsAssembly(typeof(HelpdeskDbContext).Assembly.FullName));

            if (configuration.GetValue<bool>("App:EnableSensitiveDataLogging"))
                options.EnableSensitiveDataLogging();
        });

        services.AddScoped<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<ISecretProtector, AesSecretProtector>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        AddFileStorage(services, configuration);
        services.AddSingleton<IActaPdfGenerator, ActaPdfGenerator>();
        services.AddSingleton<IExcelExporter, ExcelExporter>();
        services.AddSingleton<ISignatureImageProcessor, SignatureImageProcessor>();
        services.AddSingleton<ISlaCalculator, SlaCalculator>();

        services.AddScoped<INumberSequenceService, NumberSequenceService>();
        services.AddScoped<IWebhookDispatcher, WebhookDispatcher>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<ICompanyProvisioningService, CompanyProvisioningService>();
        services.AddScoped<IDigitalAssetService, DigitalAssetService>();
        services.AddScoped<IActaService, ActaService>();
        services.AddScoped<IAssetCustodyService, AssetCustodyService>();
        services.AddScoped<ITicketService, TicketService>();
        services.AddScoped<DatabaseSeeder>();

        // El respaldo sobrevive a la petición que lo pide, así que el servicio no puede ser scoped:
        // abre su propio ámbito para trabajar en segundo plano.
        services.AddSingleton<IDatabaseBackupService, DatabaseBackupService>();

        services.AddHttpClient("webhooks", client => client.Timeout = TimeSpan.FromSeconds(15));

        services.AddHostedService<WebhookDeliveryWorker>();
        services.AddHostedService<SlaMonitorWorker>();
        services.AddHostedService<EmailIngestionWorker>();

        return services;
    }

    /// <summary>
    /// Registra el almacén de archivos según Storage:Provider. Las rutas guardadas en base son
    /// idénticas en ambos casos, así que cambiar de proveedor no invalida registros — pero sí hay
    /// que mover los archivos existentes.
    /// </summary>
    private static void AddFileStorage(IServiceCollection services, IConfiguration configuration)
    {
        var provider = configuration.GetValue<StorageProvider>("Storage:Provider");

        if (provider != StorageProvider.S3)
        {
            services.AddSingleton<IFileStorage, LocalFileStorage>();
            return;
        }

        var s3 = configuration.GetSection("Storage:S3").Get<S3Options>() ?? new S3Options();

        services.AddSingleton<IAmazonS3>(_ =>
        {
            var config = new AmazonS3Config { RegionEndpoint = RegionEndpoint.GetBySystemName(s3.Region) };

            // Un endpoint propio permite usar MinIO o R2 con el mismo código.
            if (!string.IsNullOrWhiteSpace(s3.ServiceUrl))
            {
                config.ServiceURL = s3.ServiceUrl;
                config.ForcePathStyle = true;
            }

            // Sin credenciales explícitas se usa la cadena por defecto del SDK: rol de la
            // instancia en producción, perfil o variables de entorno en desarrollo.
            return string.IsNullOrWhiteSpace(s3.AccessKeyId)
                ? new AmazonS3Client(config)
                : new AmazonS3Client(s3.AccessKeyId, s3.SecretAccessKey, config);
        });

        services.AddSingleton<IFileStorage, S3FileStorage>();
    }
}
