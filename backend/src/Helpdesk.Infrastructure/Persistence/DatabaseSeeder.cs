using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Infrastructure.Persistence;

/// <summary>
/// Deja la base lista para usarse: catálogo de tipos de equipo, las dos empresas del grupo
/// con el texto de sus actas, un administrador y las colas de soporte con su SLA.
/// Es idempotente: se puede ejecutar en cada arranque.
/// </summary>
public class DatabaseSeeder(
    HelpdeskDbContext db,
    IPasswordHasher passwordHasher,
    ICompanyProvisioningService provisioning,
    ITenantContext tenant,
    ILogger<DatabaseSeeder> logger)
{
    private const string DeliveryDeclaration =
        "El receptor manifiesta haber recibido los equipos informáticos anteriormente descritos en las condiciones " +
        "indicadas y se compromete a su correcta custodia y utilización conforme a las políticas y procedimientos " +
        "establecidos por la organización.";

    private const string ReturnDeclaration =
        "El emisor hace entrega de los equipos informáticos anteriormente descritos, en el estado indicado, y el " +
        "Departamento de IT los recibe verificando su estado y funcionamiento. Las partes dejan constancia de la " +
        "devolución conforme a las políticas y procedimientos establecidos por la organización.";

    public async Task SeedAsync(string adminEmail, string adminPassword, CancellationToken ct = default)
    {
        tenant.SetBypass(true);

        await SeedAssetCategoriesAsync(ct);
        await SeedDigitalAssetTypesAsync(ct);
        var companies = await SeedCompaniesAsync(ct);
        await SeedAdminAsync(adminEmail, adminPassword, companies, ct);

        foreach (var company in companies)
        {
            await provisioning.ProvisionDefaultsAsync(company.Id, ct);
        }

        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);
    }

    private async Task SeedAssetCategoriesAsync(CancellationToken ct)
    {
        if (await db.AssetCategories.AnyAsync(ct)) return;

        (string Code, string Name, bool Specs, string Icon)[] catalog =
        [
            ("LAP", "Laptop", true, "laptop"),
            ("PC", "Computador de escritorio", true, "desktop"),
            ("MON", "Monitor", false, "monitor"),
            ("TEC", "Teclado", false, "keyboard"),
            ("MOU", "Mouse", false, "mouse"),
            ("CEL", "Celular", true, "smartphone"),
            ("TAB", "Tablet", true, "tablet"),
            ("IMP", "Impresora", false, "printer"),
            ("DOC", "Docking station", false, "dock"),
            ("DIA", "Diadema", false, "headset"),
            ("UPS", "UPS", false, "battery"),
            ("RED", "Equipo de red", false, "router"),
            ("ALM", "Almacenamiento externo", true, "hdd"),
            ("LIC", "Licencia de software", false, "key"),
            ("OTR", "Otro", false, "box")
        ];

        var order = 0;
        foreach (var (code, name, specs, icon) in catalog)
        {
            db.AssetCategories.Add(new AssetCategory
            {
                Code = code,
                Name = name,
                TracksSpecs = specs,
                RequiresSerial = code is not ("MOU" or "TEC" or "LIC" or "OTR"),
                Icon = icon,
                SortOrder = order += 10
            });
        }

        logger.LogInformation("Catálogo de tipos de equipo creado ({Count} tipos)", catalog.Length);
    }

    /// <summary>
    /// Tipos de nodo del inventario digital. Cubren la jerarquía habitual: una cuenta de proveedor
    /// que contiene regiones, que contienen servidores, sobre los que viven sitios y aplicaciones.
    /// </summary>
    private async Task SeedDigitalAssetTypesAsync(CancellationToken ct)
    {
        if (await db.DigitalAssetTypes.AnyAsync(ct)) return;

        (string Code, string Name, bool Container, string? IdLabel, string Icon)[] catalog =
        [
            ("CTA", "Cuenta de proveedor", true, "ID de cuenta", "building"),
            ("SUS", "Suscripción o plan", true, "N.º de suscripción", "receipt"),
            ("REG", "Región o zona", true, "Código de región", "globe"),
            ("PRY", "Proyecto", true, "ID del proyecto", "folder"),
            ("SRV", "Servidor o instancia", true, "ID de instancia", "server"),
            ("BDD", "Base de datos", false, "Nombre o endpoint", "database"),
            ("ALM", "Almacenamiento", false, "Bucket o contenedor", "hard-drive"),
            ("RED", "Red o VPC", true, "ID de la red", "network"),
            ("DOM", "Dominio", true, "Nombre de dominio", "globe-lock"),
            ("DNS", "Zona DNS", false, "Zona", "list-tree"),
            ("WEB", "Sitio web", false, "Dominio del sitio", "monitor"),
            ("APW", "Aplicación web", false, "URL de la aplicación", "app-window"),
            ("API", "API o servicio", false, "URL base", "plug"),
            ("AND", "App Android", false, "Package name", "smartphone"),
            ("IOS", "App iOS", false, "Bundle ID", "smartphone"),
            ("REP", "Repositorio", false, "URL del repositorio", "git-branch"),
            ("COR", "Cuenta de correo", false, "Dirección", "mail"),
            ("CRT", "Certificado SSL", false, "Emisor y dominio", "shield-check"),
            ("LIC", "Licencia de software", false, "N.º de licencia", "key-round"),
            ("OTR", "Otro", true, "Identificador", "box"),
        ];

        var order = 0;
        foreach (var (code, name, container, idLabel, icon) in catalog)
        {
            db.DigitalAssetTypes.Add(new DigitalAssetType
            {
                Code = code,
                Name = name,
                IsContainer = container,
                IdentifierLabel = idLabel,
                Icon = icon,
                SortOrder = order += 10,
            });
        }

        logger.LogInformation("Catálogo de tipos del inventario digital creado ({Count} tipos)", catalog.Length);
    }

    private async Task<List<Company>> SeedCompaniesAsync(CancellationToken ct)
    {
        // Colores y estilo de encabezado tomados de las actas reales en docs/actas/.
        (string Code, string Name, string It, string Brand, string Title, ActaHeaderStyle Header)[] seed =
        [
            ("IC", "ICARGY", "DEPARTAMENTO IT ICARGY", "#1F497D", "#0090E8", ActaHeaderStyle.Band),
            ("EF", "EFACTURITY", "DEPARTAMENTO IT EFACTURITY", "#502078", "#502078", ActaHeaderStyle.Plain)
        ];

        var companies = new List<Company>();

        foreach (var (code, name, it, brand, titleColor, headerStyle) in seed)
        {
            var company = await db.Companies.FirstOrDefaultAsync(c => c.Code == code, ct);
            if (company is null)
            {
                company = new Company
                {
                    Code = code,
                    Name = name,
                    LegalName = name,
                    City = "Guayaquil",
                    ItDepartmentName = it,
                    PrimaryColor = brand,
                    TitleColor = titleColor,
                    ActaHeaderStyle = headerStyle,
                    ActaDeliveryPrefix = $"ACT-{code}",
                    ActaReturnPrefix = $"DEV-{code}",
                    TicketPrefix = $"TK-{code}",
                    DeliveryDeclaration = DeliveryDeclaration,
                    ReturnDeclaration = ReturnDeclaration,
                    DeliveryTitle = "ACTA DE ENTREGA Y RECEPCIÓN DE EQUIPOS INFORMÁTICOS",
                    ReturnTitle = "ACTA DE DEVOLUCIÓN Y RECEPCIÓN DE EQUIPOS INFORMÁTICOS"
                };
                db.Companies.Add(company);
                logger.LogInformation("Empresa {Name} creada", name);
            }

            companies.Add(company);
        }

        await db.SaveChangesAsync(ct);
        return companies;
    }

    private async Task SeedAdminAsync(string email, string password, List<Company> companies, CancellationToken ct)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var admin = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == normalized, ct);

        if (admin is null)
        {
            admin = new User
            {
                Email = normalized,
                FullName = "Administrador",
                PasswordHash = passwordHasher.Hash(password),
                IsSuperAdmin = true,
                IsActive = true,
                MustChangePassword = true
            };
            db.Users.Add(admin);
            logger.LogWarning("Usuario administrador creado: {Email}. Cambie la contraseña en el primer ingreso.", normalized);
        }

        await db.SaveChangesAsync(ct);

        foreach (var company in companies)
        {
            var exists = await db.UserCompanies.IgnoreQueryFilters()
                .AnyAsync(uc => uc.UserId == admin.Id && uc.CompanyId == company.Id, ct);
            if (exists) continue;

            db.UserCompanies.Add(new UserCompany
            {
                UserId = admin.Id,
                CompanyId = company.Id,
                Role = CompanyRole.CompanyAdmin,
                IsDefault = company.Code == "IC"
            });
        }

        await db.SaveChangesAsync(ct);
    }
}
