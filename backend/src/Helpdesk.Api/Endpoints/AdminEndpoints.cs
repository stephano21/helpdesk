using System.Linq.Expressions;
using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Api.Contracts;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

/// <summary>Gestión de empresas (superadmin) y de los usuarios de la empresa activa.</summary>
public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var companies = app.MapGroup("/api/companies").WithTags("Empresas").RequireAuthorization(Policies.Member);
        companies.MapGet("/", ListCompaniesAsync);
        companies.MapGet("/current", GetCurrentCompanyAsync);
        companies.MapPut("/current", UpdateCurrentCompanyAsync).RequireAuthorization(Policies.CompanyAdmin);
        companies.MapPost("/current/logo", UploadLogoAsync).RequireAuthorization(Policies.CompanyAdmin).DisableAntiforgery();
        companies.MapGet("/current/logo", GetLogoAsync).AllowAnonymous();
        companies.MapPost("/", CreateCompanyAsync).RequireAuthorization(Policies.SuperAdmin);
        companies.MapGet("/all", ListAllCompaniesAsync).RequireAuthorization(Policies.SuperAdmin);
        companies.MapGet("/current/sequences", ListSequencesAsync).RequireAuthorization(Policies.CompanyAdmin);
        companies.MapPut("/current/sequences/{scope}", SetSequenceAsync).RequireAuthorization(Policies.CompanyAdmin);

        companies.MapGet("/current/storage", CheckStorageAsync).RequireAuthorization(Policies.CompanyAdmin);

        var users = app.MapGroup("/api/users").WithTags("Usuarios").RequireAuthorization(Policies.CompanyAdmin);
        users.MapGet("/", ListUsersAsync);
        users.MapPost("/", CreateUserAsync);
        users.MapPut("/{id:guid}", UpdateUserAsync);
        users.MapPost("/{id:guid}/reset-password", ResetPasswordAsync);
        users.MapGet("/technicians", ListTechniciansAsync).RequireAuthorization(Policies.Technician);
        users.MapGet("/all", ListAllUsersAsync).RequireAuthorization(Policies.SuperAdmin);
        users.MapPut("/{id:guid}/memberships", SetMembershipsAsync).RequireAuthorization(Policies.SuperAdmin);
    }

    private static async Task<IResult> ListCompaniesAsync(
        HttpContext http, HelpdeskDbContext db, ITenantContext tenant, ICurrentUser currentUser, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var query = db.Companies.AsNoTracking().Where(c => c.IsActive);

        if (!currentUser.IsSuperAdmin)
        {
            var accessible = http.User.AccessibleCompanyIds().ToList();
            query = query.Where(c => accessible.Contains(c.Id));
        }

        var items = await query.OrderBy(c => c.Name).Select(Project).ToListAsync(ct);
        tenant.SetBypass(false);
        return TypedResults.Ok(items);
    }

    private static async Task<IResult> GetCurrentCompanyAsync(HttpContext http, HelpdeskDbContext db, CancellationToken ct)
    {
        var company = await db.Companies.AsNoTracking()
            .Where(c => c.Id == http.User.CompanyId())
            .Select(Project)
            .FirstOrDefaultAsync(ct);

        return company is null ? TypedResults.NotFound() : TypedResults.Ok(company);
    }

    private static async Task<IResult> UpdateCurrentCompanyAsync(
        UpsertCompanyRequest request, HttpContext http, HelpdeskDbContext db, CancellationToken ct)
    {
        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == http.User.CompanyId(), ct);
        if (company is null) return TypedResults.NotFound();

        Apply(company, request);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Alta de empresa. Además de crearla, la deja utilizable: da acceso de administrador a quien
    /// la creó —sin eso la empresa quedaría huérfana, porque el token sólo lista las empresas donde
    /// el usuario es miembro— y le siembra sus colas de soporte y políticas de SLA.
    /// </summary>
    private static async Task<IResult> CreateCompanyAsync(
        UpsertCompanyRequest request, HttpContext http, HelpdeskDbContext db,
        ICompanyProvisioningService provisioning, ITenantContext tenant, CancellationToken ct)
    {
        tenant.SetBypass(true);

        // A diferencia del resto de códigos internos, éste sí se puede dictar: queda impreso en el
        // número de cada acta para siempre y ICARGY → IC es una decisión de la empresa, no del
        // sistema. Si no lo indican, se deriva del nombre.
        var usados = await db.Companies.Select(c => c.Code).ToListAsync(ct);
        var code = string.IsNullOrWhiteSpace(request.Code)
            ? CatalogCode.From(request.Name, usados)
            : request.Code.Trim().ToUpperInvariant();

        if (code.Length is < 2 or > 6)
            return TypedResults.Problem("El código de la empresa debe tener entre 2 y 6 caracteres.", statusCode: 400);

        if (usados.Any(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)))
            return TypedResults.Problem($"Ya existe una empresa con el código {code}.", statusCode: 400);

        var company = new Company { Code = code };
        Apply(company, request);

        // Los prefijos salen del código para que la numeración nazca consistente. Quien quiera otra
        // cosa los cambia luego en «Plantilla del acta»; aquí nadie tiene que teclearlos.
        if (string.IsNullOrWhiteSpace(request.ActaDeliveryPrefix)) company.ActaDeliveryPrefix = $"ACT-{code}";
        if (string.IsNullOrWhiteSpace(request.ActaReturnPrefix)) company.ActaReturnPrefix = $"DEV-{code}";
        if (string.IsNullOrWhiteSpace(request.TicketPrefix)) company.TicketPrefix = $"TK-{code}";
        if (string.IsNullOrWhiteSpace(request.ItDepartmentName))
            company.ItDepartmentName = $"DEPARTAMENTO IT {company.Name.ToUpperInvariant()}";
        db.Companies.Add(company);
        await db.SaveChangesAsync(ct);

        db.UserCompanies.Add(new UserCompany
        {
            UserId = http.User.UserId(),
            CompanyId = company.Id,
            Role = CompanyRole.CompanyAdmin
        });
        await db.SaveChangesAsync(ct);

        await provisioning.ProvisionDefaultsAsync(company.Id, ct);

        return TypedResults.Created($"/api/companies/{company.Id}", new { company.Id, company.Code });
    }

    /// <summary>
    /// Correlativos vigentes de la empresa. Sirven para arrancar el sistema desde el número que la
    /// empresa ya lleva en papel, en vez de reiniciar la numeración desde uno.
    /// </summary>
    private static async Task<IResult> ListSequencesAsync(
        HttpContext http, HelpdeskDbContext db, INumberSequenceService sequences, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct);
        if (company is null) return TypedResults.NotFound();

        var year = DateTime.UtcNow.Year;
        var result = new List<SequenceDto>();

        foreach (var (scope, label) in ScopesOf(year))
        {
            var lastValue = await sequences.PeekAsync(companyId, scope, ct);
            var highest = await HighestUsedAsync(db, companyId, scope, year, ct);

            result.Add(new SequenceDto(scope, label, lastValue, NextNumberFor(company, scope, year, lastValue + 1), highest));
        }

        return TypedResults.Ok(result);
    }

    /// <summary>
    /// Fija un correlativo. No se permite bajarlo por debajo del número más alto ya emitido:
    /// eso provocaría documentos con número repetido, que es justo lo que el correlativo evita.
    /// </summary>
    private static async Task<IResult> SetSequenceAsync(
        string scope, SetSequenceRequest request, HttpContext http, HelpdeskDbContext db,
        INumberSequenceService sequences, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();
        var year = DateTime.UtcNow.Year;

        if (!ScopesOf(year).Any(s => s.Scope == scope))
            return TypedResults.Problem("Correlativo desconocido.", statusCode: 400);

        if (request.LastValue < 0)
            return TypedResults.Problem("El correlativo no puede ser negativo.", statusCode: 400);

        var highest = await HighestUsedAsync(db, companyId, scope, year, ct);
        if (request.LastValue < highest)
            return TypedResults.Problem(
                $"No se puede bajar el correlativo a {request.LastValue}: ya existe un documento con el número {highest}.",
                statusCode: 400);

        await sequences.SetAsync(companyId, scope, request.LastValue, ct);
        return TypedResults.NoContent();
    }

    private static (string Scope, string Label)[] ScopesOf(int year) =>
    [
        ($"acta:{ActaType.Delivery}", "Actas de entrega"),
        ($"acta:{ActaType.Return}", "Actas de devolución"),
        ($"ticket:{year}", $"Tickets {year}")
    ];

    private static async Task<int> HighestUsedAsync(
        HelpdeskDbContext db, Guid companyId, string scope, int year, CancellationToken ct)
    {
        if (scope == $"ticket:{year}")
        {
            return await db.Tickets.IgnoreQueryFilters()
                .Where(t => t.CompanyId == companyId && t.CreatedAt.Year == year)
                .Select(t => (int?)t.Sequence).MaxAsync(ct) ?? 0;
        }

        var type = scope == $"acta:{ActaType.Return}" ? ActaType.Return : ActaType.Delivery;
        return await db.Actas.IgnoreQueryFilters()
            .Where(a => a.CompanyId == companyId && a.Type == type)
            .Select(a => (int?)a.Sequence).MaxAsync(ct) ?? 0;
    }

    private static string NextNumberFor(Company company, string scope, int year, int next) =>
        scope == $"ticket:{year}"
            ? $"{company.TicketPrefix}-{year}-{next:0000}"
            : NumberSequenceService.BuildActaNumber(
                company, scope == $"acta:{ActaType.Return}" ? ActaType.Return : ActaType.Delivery, next);

    /// <summary>Vista global del superadmin: todas las empresas con su tamaño de un vistazo.</summary>
    private static async Task<IResult> ListAllCompaniesAsync(HelpdeskDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        tenant.SetBypass(true);

        var items = await db.Companies.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CompanyOverview(
                c.Id, c.Code, c.Name, c.PrimaryColor, c.IsActive,
                db.UserCompanies.Count(uc => uc.CompanyId == c.Id),
                db.Employees.Count(e => e.CompanyId == c.Id && e.DeletedAt == null),
                db.Assets.Count(a => a.CompanyId == c.Id && a.DeletedAt == null),
                db.Tickets.Count(t => t.CompanyId == c.Id),
                db.Actas.Count(a => a.CompanyId == c.Id)))
            .ToListAsync(ct);

        tenant.SetBypass(false);
        return TypedResults.Ok(items);
    }

    /// <summary>Todos los usuarios del sistema con sus empresas, sin importar cuál esté activa.</summary>
    /// <summary>
    /// Todos los usuarios del grupo, para el superadministrador. Paginado y con búsqueda, igual que
    /// el listado por empresa: las dos pantallas son la misma y deben devolver la misma forma.
    /// </summary>
    private static async Task<IResult> ListAllUsersAsync(
        HelpdeskDbContext db, ITenantContext tenant,
        string? search, int? page, int? pageSize, CancellationToken ct)
    {
        var (currentPage, size) = Paging.Normalize(page, pageSize);
        tenant.SetBypass(true);

        var query = db.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(u =>
                EF.Functions.ILike(u.FullName, term) ||
                EF.Functions.ILike(u.Email, term));
        }

        var total = await query.CountAsync(ct);
        var users = await query
            .Include(u => u.Companies).ThenInclude(uc => uc.Company)
            .OrderByDescending(u => u.IsSuperAdmin).ThenBy(u => u.FullName)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        tenant.SetBypass(false);

        var items = users.Select(u => new UserDto(
            u.Id, u.Email, u.FullName, u.Phone, u.IsActive, u.IsSuperAdmin, u.LastLoginAt,
            u.Companies.Select(uc => new UserCompanyDto(uc.CompanyId, uc.Company.Name, uc.Role, uc.IsDefault)).ToList()))
            .ToList();

        return TypedResults.Ok(new PagedResult<UserDto>(items, total, currentPage, size));
    }

    /// <summary>
    /// Define en qué empresas entra un usuario y con qué rol. Reemplaza la lista completa:
    /// lo que no venga en la petición se revoca, y al revocar se cierran sus sesiones abiertas
    /// para que un token vigente no siga dando acceso a la empresa que se le quitó.
    /// </summary>
    private static async Task<IResult> SetMembershipsAsync(
        Guid id, SetMembershipsRequest request, HelpdeskDbContext db,
        ITenantContext tenant, ICurrentUser currentUser, CancellationToken ct)
    {
        tenant.SetBypass(true);

        var user = await db.Users.Include(u => u.Companies).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return TypedResults.NotFound();

        if (user.Id == currentUser.UserId && request.Memberships.Count == 0)
            return TypedResults.Problem("No puede quitarse el acceso a todas las empresas a sí mismo.", statusCode: 400);

        var requestedIds = request.Memberships.Select(m => m.CompanyId).ToList();
        var existingCompanies = await db.Companies.Where(c => requestedIds.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct);
        if (existingCompanies.Count != requestedIds.Distinct().Count())
            return TypedResults.Problem("Una o más empresas indicadas no existen.", statusCode: 400);

        var revoked = user.Companies.Where(uc => !requestedIds.Contains(uc.CompanyId)).ToList();
        db.UserCompanies.RemoveRange(revoked);

        foreach (var membership in request.Memberships)
        {
            var current = user.Companies.FirstOrDefault(uc => uc.CompanyId == membership.CompanyId);
            if (current is null)
            {
                db.UserCompanies.Add(new UserCompany
                {
                    UserId = user.Id,
                    CompanyId = membership.CompanyId,
                    Role = membership.Role,
                    IsDefault = membership.IsDefault
                });
            }
            else
            {
                current.Role = membership.Role;
                current.IsDefault = membership.IsDefault;
            }
        }

        if (revoked.Count > 0)
        {
            var sessions = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(ct);
            foreach (var session in sessions) session.RevokedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> UploadLogoAsync(
        IFormFile file, HttpContext http, HelpdeskDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg"))
            return TypedResults.Problem("El logo debe ser PNG o JPG.", statusCode: 400);
        if (file.Length > 2 * 1024 * 1024)
            return TypedResults.Problem("El logo supera los 2 MB.", statusCode: 400);

        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == http.User.CompanyId(), ct);
        if (company is null) return TypedResults.NotFound();

        await using var stream = file.OpenReadStream();
        if (company.LogoPath is not null) await storage.DeleteAsync(company.LogoPath, ct);
        company.LogoPath = await storage.SaveAsync(stream, Path.Combine("logos", company.Id.ToString()), file.FileName, ct);

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new { company.LogoPath });
    }

    private static async Task<IResult> GetLogoAsync(
        Guid companyId, HelpdeskDbContext db, IFileStorage storage, ITenantContext tenant, CancellationToken ct)
    {
        tenant.SetBypass(true);
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct);
        if (company?.LogoPath is null) return TypedResults.NotFound();

        var stream = await storage.TryOpenReadAsync(company.LogoPath, ct);
        if (stream is null) return TypedResults.NotFound();

        var contentType = Path.GetExtension(company.LogoPath).ToLowerInvariant() == ".png" ? "image/png" : "image/jpeg";
        return TypedResults.File(stream, contentType);
    }

    /// <summary>
    /// Comprueba que el almacén de archivos responde: escribe un objeto de prueba, lo lee y lo
    /// borra. Sirve para confirmar credenciales y permisos de S3 sin tener que subir un acta.
    /// </summary>
    private static async Task<IResult> CheckStorageAsync(IFileStorage storage, CancellationToken ct)
    {
        var contenido = $"prueba de escritura {DateTimeOffset.UtcNow:O}";
        var inicio = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            var ruta = await storage.SaveBytesAsync(
                System.Text.Encoding.UTF8.GetBytes(contenido), "diagnostico", "prueba.txt", ct);

            await using var leido = await storage.TryOpenReadAsync(ruta, ct);
            if (leido is null)
                return TypedResults.Problem("Se escribió el archivo pero no se pudo volver a leer.", statusCode: 500);

            using var lector = new StreamReader(leido);
            var recuperado = await lector.ReadToEndAsync(ct);
            await storage.DeleteAsync(ruta, ct);

            return TypedResults.Ok(new
            {
                proveedor = storage.ProviderName,
                escritura = true,
                lectura = recuperado == contenido,
                borrado = !await storage.ExistsAsync(ruta, ct),
                milisegundos = inicio.ElapsedMilliseconds,
                ruta,
            });
        }
        catch (Exception ex)
        {
            return TypedResults.Problem(
                $"El almacén no respondió: {ex.Message}", statusCode: 500, title: "Almacenamiento inaccesible");
        }
    }

    /// <summary>
    /// Usuarios con acceso a la empresa activa. Va paginado porque en un grupo grande esta lista
    /// crece sin techo, y con búsqueda por nombre o correo, que es como se busca a una persona.
    /// </summary>
    private static async Task<IResult> ListUsersAsync(
        HttpContext http, HelpdeskDbContext db, ITenantContext tenant,
        string? search, int? page, int? pageSize, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();
        var (currentPage, size) = Paging.Normalize(page, pageSize);

        tenant.SetBypass(true);

        var query = db.Users.AsNoTracking()
            .Where(u => u.Companies.Any(uc => uc.CompanyId == companyId));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(u =>
                EF.Functions.ILike(u.FullName, term) ||
                EF.Functions.ILike(u.Email, term));
        }

        var total = await query.CountAsync(ct);
        var users = await query
            .Include(u => u.Companies).ThenInclude(uc => uc.Company)
            .OrderBy(u => u.FullName)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        tenant.SetBypass(false);

        var items = users.Select(u => new UserDto(
            u.Id, u.Email, u.FullName, u.Phone, u.IsActive, u.IsSuperAdmin, u.LastLoginAt,
            u.Companies.Select(uc => new UserCompanyDto(uc.CompanyId, uc.Company.Name, uc.Role, uc.IsDefault)).ToList()))
            .ToList();

        return TypedResults.Ok(new PagedResult<UserDto>(items, total, currentPage, size));
    }

    private static async Task<IResult> ListTechniciansAsync(HttpContext http, HelpdeskDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();
        tenant.SetBypass(true);

        var items = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && u.Companies.Any(uc =>
                uc.CompanyId == companyId && uc.Role != CompanyRole.Employee))
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToListAsync(ct);

        tenant.SetBypass(false);
        return TypedResults.Ok(items);
    }

    private static async Task<IResult> CreateUserAsync(
        CreateUserRequest request, HttpContext http, HelpdeskDbContext db,
        IPasswordHasher hasher, ITenantContext tenant, ICurrentUser currentUser, CancellationToken ct)
    {
        if (request.Password.Length < 10)
            return TypedResults.Problem("La contraseña debe tener al menos 10 caracteres.", statusCode: 400);
        if (request.IsSuperAdmin && !currentUser.IsSuperAdmin)
            return TypedResults.Problem("Sólo un superadministrador puede crear otro superadministrador.", statusCode: 403);

        var companyId = http.User.CompanyId();
        var email = request.Email.Trim().ToLowerInvariant();
        tenant.SetBypass(true);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            user = new User
            {
                Email = email,
                FullName = request.FullName.Trim(),
                Phone = request.Phone,
                PasswordHash = hasher.Hash(request.Password),
                IsSuperAdmin = request.IsSuperAdmin,
                MustChangePassword = true
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
        }

        var alreadyMember = await db.UserCompanies.AnyAsync(uc => uc.UserId == user.Id && uc.CompanyId == companyId, ct);
        if (alreadyMember)
            return TypedResults.Problem("El usuario ya pertenece a esta empresa.", statusCode: 400);

        db.UserCompanies.Add(new UserCompany
        {
            UserId = user.Id,
            CompanyId = companyId,
            Role = request.Role,
            IsDefault = true
        });

        // Vincular con la ficha del empleado permite que vea sus equipos en el portal.
        if (request.EmployeeId is { } employeeId)
        {
            var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId && e.CompanyId == companyId, ct);
            if (employee is null)
                return TypedResults.Problem("La persona indicada no existe en esta empresa.", statusCode: 400);
            if (employee.UserId is { } yaTiene && yaTiene != user.Id)
                return TypedResults.Problem("Esa persona ya tiene una cuenta vinculada.", statusCode: 400);

            // Una cuenta representa a una sola persona: si ya está en otra ficha, no se roba.
            var otraFicha = await db.Employees.AnyAsync(
                e => e.UserId == user.Id && e.Id != employee.Id, ct);
            if (otraFicha)
                return TypedResults.Problem("Ese correo ya está vinculado a otra persona.", statusCode: 400);

            employee.UserId = user.Id;
        }

        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);
        return TypedResults.Created($"/api/users/{user.Id}", new { user.Id });
    }

    private static async Task<IResult> UpdateUserAsync(
        Guid id, UpdateUserRequest request, HttpContext http, HelpdeskDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();
        tenant.SetBypass(true);

        var user = await db.Users.Include(u => u.Companies).FirstOrDefaultAsync(u => u.Id == id, ct);
        var membership = user?.Companies.FirstOrDefault(uc => uc.CompanyId == companyId);
        if (user is null || membership is null) return TypedResults.NotFound();

        user.FullName = request.FullName.Trim();
        user.Phone = request.Phone;
        user.IsActive = request.IsActive;
        if (request.Role is { } role) membership.Role = role;

        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ResetPasswordAsync(
        Guid id, ResetPasswordRequest request, HttpContext http, HelpdeskDbContext db,
        IPasswordHasher hasher, ITenantContext tenant, CancellationToken ct)
    {
        if (request.NewPassword.Length < 10)
            return TypedResults.Problem("La contraseña debe tener al menos 10 caracteres.", statusCode: 400);

        var companyId = http.User.CompanyId();
        tenant.SetBypass(true);

        var user = await db.Users.Include(u => u.Companies).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null || user.Companies.All(uc => uc.CompanyId != companyId)) return TypedResults.NotFound();

        user.PasswordHash = hasher.Hash(request.NewPassword);
        user.MustChangePassword = true;

        var sessions = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(ct);
        foreach (var session in sessions) session.RevokedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);
        return TypedResults.NoContent();
    }

    /// <summary>El código de la empresa se fija al crearla y no se toca al editar.</summary>
    private static void Apply(Company company, UpsertCompanyRequest request)
    {
        company.Name = request.Name.Trim();
        company.LegalName = request.LegalName;
        company.TaxId = request.TaxId;
        company.City = request.City;
        company.Address = request.Address;
        company.Phone = request.Phone;
        company.Email = request.Email;
        company.PrimaryColor = request.PrimaryColor;
        company.TitleColor = request.TitleColor;
        company.ActaHeaderStyle = request.ActaHeaderStyle;
        // Al editar llegan siempre; al crear pueden venir vacíos y se derivan del código.
        if (!string.IsNullOrWhiteSpace(request.ItDepartmentName)) company.ItDepartmentName = request.ItDepartmentName;
        if (!string.IsNullOrWhiteSpace(request.ActaDeliveryPrefix)) company.ActaDeliveryPrefix = request.ActaDeliveryPrefix;
        if (!string.IsNullOrWhiteSpace(request.ActaReturnPrefix)) company.ActaReturnPrefix = request.ActaReturnPrefix;
        if (!string.IsNullOrWhiteSpace(request.TicketPrefix)) company.TicketPrefix = request.TicketPrefix;
        company.DeliveryTitle = request.DeliveryTitle;
        company.ReturnTitle = request.ReturnTitle;
        company.DeliveryDeclaration = request.DeliveryDeclaration;
        company.ReturnDeclaration = request.ReturnDeclaration;
        company.IsActive = request.IsActive;
    }

    /// <summary>Proyección traducible a SQL; ver la nota equivalente en AssetEndpoints.</summary>
    private static readonly Expression<Func<Company, CompanyDto>> Project = c => new CompanyDto(
        c.Id, c.Code, c.Name, c.LegalName, c.TaxId, c.City, c.Address, c.Phone, c.Email,
        c.PrimaryColor, c.TitleColor, c.ActaHeaderStyle, c.LogoPath, c.ItDepartmentName, c.ActaDeliveryPrefix, c.ActaReturnPrefix,
        c.TicketPrefix, c.DeliveryTitle, c.ReturnTitle, c.DeliveryDeclaration, c.ReturnDeclaration, c.IsActive);
}

public record ResetPasswordRequest(string NewPassword);

public record CompanyOverview(
    Guid Id, string Code, string Name, string PrimaryColor, bool IsActive,
    int Users, int Employees, int Assets, int Tickets, int Actas);

public record SetMembershipsRequest(IReadOnlyList<MembershipInput> Memberships);

public record MembershipInput(Guid CompanyId, CompanyRole Role, bool IsDefault = false);
