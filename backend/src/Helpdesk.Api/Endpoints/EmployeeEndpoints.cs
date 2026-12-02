using System.Linq.Expressions;
using System.Text.Json;
using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Api.Contracts;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Infrastructure.Persistence;
using Helpdesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

public static class EmployeeEndpoints
{
    public static void MapEmployeeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/employees").WithTags("Empleados").RequireAuthorization(Policies.Technician);

        group.MapGet("/", ListAsync);
        group.MapGet("/summary", GetSummaryAsync);
        group.MapGet("/export", ExportAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapGet("/{id:guid}/assets", GetAssetsAsync);
        group.MapGet("/{id:guid}/elsewhere", GetElsewhereAsync);
        group.MapPost("/{id:guid}/transfer", TransferAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapPost("/{id:guid}/portal-access", GrantPortalAccessAsync).RequireAuthorization(Policies.CompanyAdmin);
        group.MapDelete("/{id:guid}/portal-access", RevokePortalAccessAsync).RequireAuthorization(Policies.CompanyAdmin);
    }

    private static async Task<IResult> ListAsync(
        HelpdeskDbContext db, string? search, EmployeeStatus? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (currentPage, size) = Paging.Normalize(page, pageSize);
        var query = Filter(db, search, status);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(e => e.FullName)
            .Skip((currentPage - 1) * size)
            .Take(size)
            .Select(Project(db))
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<EmployeeDto>(items, total, currentPage, size));
    }

    /// <summary>Filtros del listado, compartidos por el listado, el resumen y la exportación.</summary>
    private static IQueryable<Employee> Filter(HelpdeskDbContext db, string? search, EmployeeStatus? status)
    {
        var query = db.Employees.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(e =>
                EF.Functions.ILike(e.FullName, term) ||
                (e.Email != null && EF.Functions.ILike(e.Email, term)) ||
                (e.DocumentId != null && EF.Functions.ILike(e.DocumentId, term)) ||
                (e.Department != null && EF.Functions.ILike(e.Department, term)));
        }

        if (status is { } value) query = query.Where(e => e.Status == value);

        return query;
    }

    private static async Task<IResult> GetSummaryAsync(
        HelpdeskDbContext db, string? search, EmployeeStatus? status, CancellationToken ct)
    {
        var query = Filter(db, search, status);

        var summary = await query
            .GroupBy(e => 1)
            .Select(g => new EmployeeListSummary(
                g.Count(),
                g.Count(e => e.Status == EmployeeStatus.Active),
                g.Count(e => e.Status == EmployeeStatus.OnLeave),
                g.Count(e => e.Status == EmployeeStatus.Inactive),
                g.Count(e => e.Assignments.Any(a => a.Status == AssignmentStatus.Active)),
                g.Count(e => e.UserId != null)))
            .FirstOrDefaultAsync(ct);

        return TypedResults.Ok(summary ?? new EmployeeListSummary(0, 0, 0, 0, 0, 0));
    }

    private static async Task<IResult> ExportAsync(
        HelpdeskDbContext db, IExcelExporter excel, ITenantContext tenant,
        string? search, EmployeeStatus? status, CancellationToken ct)
    {
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == tenant.CompanyId, ct);
        if (company is null) return TypedResults.Problem("Empresa no encontrada.", statusCode: 400);

        var rows = await Filter(db, search, status)
            .OrderBy(e => e.FullName)
            .Take(Paging.MaxExportRows + 1)
            .Select(e => new
            {
                e.Code, e.FullName, e.DocumentId, e.Position, e.Department, e.Email, e.Phone,
                e.Location, e.Status, e.HireDate, e.TerminationDate,
                Equipos = e.Assignments.Count(a => a.Status == AssignmentStatus.Active),
                Portal = e.UserId != null
            })
            .ToListAsync(ct);

        var truncated = rows.Count > Paging.MaxExportRows;
        if (truncated) rows.RemoveAt(rows.Count - 1);

        var filters = new List<ExcelFilter>();
        if (!string.IsNullOrWhiteSpace(search)) filters.Add(new ExcelFilter("Búsqueda", search.Trim()));
        if (status is { } value) filters.Add(new ExcelFilter("Estado", Describe(value)));

        var bytes = excel.Build(new ExcelReport(
            SheetName: "Personas",
            Title: "Personas",
            Company: company.Name,
            Columns:
            [
                new ExcelColumn("Código"), new ExcelColumn("Nombre"), new ExcelColumn("Cédula"),
                new ExcelColumn("Cargo"), new ExcelColumn("Área"), new ExcelColumn("Correo"),
                new ExcelColumn("Teléfono"), new ExcelColumn("Ubicación"), new ExcelColumn("Estado"),
                new ExcelColumn("Ingreso", ExcelFormat.Date), new ExcelColumn("Salida", ExcelFormat.Date),
                new ExcelColumn("Equipos a cargo", ExcelFormat.Number), new ExcelColumn("Acceso al portal")
            ],
            Rows: [.. rows.Select(r => new object?[]
            {
                r.Code, r.FullName, r.DocumentId, r.Position, r.Department, r.Email, r.Phone,
                r.Location, Describe(r.Status), r.HireDate, r.TerminationDate,
                r.Equipos, r.Portal ? "Sí" : "No"
            })],
            Filters: filters,
            Truncated: truncated));

        return TypedResults.File(bytes, ExcelFileName.ContentType, ExcelFileName.For("personas", company));
    }

    private static string Describe(EmployeeStatus status) => status switch
    {
        EmployeeStatus.Active => "Activo",
        EmployeeStatus.OnLeave => "De licencia",
        EmployeeStatus.Inactive => "Inactivo",
        _ => status.ToString()
    };

    private static async Task<IResult> GetAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(Project(db))
            .FirstOrDefaultAsync(ct);

        return employee is null ? TypedResults.NotFound() : TypedResults.Ok(employee);
    }

    private static async Task<IResult> CreateAsync(UpsertEmployeeRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var employee = new Employee();
        Apply(employee, request);
        db.Employees.Add(employee);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/employees/{employee.Id}", new { employee.Id });
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpsertEmployeeRequest request, HelpdeskDbContext db, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (employee is null) return TypedResults.NotFound();

        if (string.IsNullOrWhiteSpace(request.FullName))
            return TypedResults.Problem("El nombre es obligatorio.", statusCode: 400);

        if (request.TerminationDate is { } end && request.HireDate is { } start && end < start)
            return TypedResults.Problem("La fecha de salida no puede ser anterior a la de ingreso.", statusCode: 400);

        Apply(employee, request);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>Baja lógica. Se bloquea si el empleado aún tiene equipos en su poder.</summary>
    private static async Task<IResult> DeleteAsync(Guid id, HelpdeskDbContext db, CancellationToken ct)
    {
        var employee = await db.Employees.Include(e => e.Assignments).FirstOrDefaultAsync(e => e.Id == id, ct);
        if (employee is null) return TypedResults.NotFound();

        if (employee.Assignments.Any(a => a.Status == AssignmentStatus.Active))
            return TypedResults.Problem(
                "No se puede eliminar: el empleado tiene equipos asignados. Registre primero el acta de devolución.",
                statusCode: 400);

        // Darlo de baja sin más dejaría esas ubicaciones sin quién responda por sus equipos, y en
        // silencio: quien lo hace tiene que nombrar antes al relevo.
        var responsableDe = await db.Locations
            .Where(l => l.ResponsibleEmployeeId == id)
            .Select(l => l.Name)
            .ToListAsync(ct);

        if (responsableDe.Count > 0)
            return TypedResults.Problem(
                $"No se puede eliminar: es responsable de {string.Join(", ", responsableDe)}. " +
                "Nombre otro responsable en Configuración → Ubicaciones.",
                statusCode: 400);

        employee.DeletedAt = DateTimeOffset.UtcNow;
        employee.Status = EmployeeStatus.Inactive;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Traspasa la persona a otra empresa del grupo.
    ///
    /// No mueve la ficha de empresa, y eso es lo importante: <see cref="Employee"/> está filtrado
    /// por empresa, así que cambiarle el CompanyId dejaría sin nombre la cadena de custodia de los
    /// equipos que tuvo aquí. Lo que hace es lo que pasa en la realidad entre empresas hermanas:
    /// se abre una ficha nueva allá y, si la persona se va, se cierra la de aquí. Las dos quedan
    /// enlazadas por <see cref="Employee.GroupPersonId"/>.
    /// </summary>
    private static async Task<IResult> TransferAsync(
        Guid id, TransferEmployeeRequest request, HttpContext http, HelpdeskDbContext db,
        ITenantContext tenant, ICurrentUser currentUser, CancellationToken ct)
    {
        var employee = await db.Employees.Include(e => e.Assignments).FirstOrDefaultAsync(e => e.Id == id, ct);
        if (employee is null) return TypedResults.NotFound();

        if (request.TargetCompanyId == employee.CompanyId)
            return TypedResults.Problem("La persona ya pertenece a esa empresa.", statusCode: 400);

        // No se empuja gente a una empresa a la que uno no entra.
        if (!currentUser.IsSuperAdmin && !http.User.AccessibleCompanyIds().Contains(request.TargetCompanyId))
            return TypedResults.Problem("No tiene acceso a la empresa de destino.", statusCode: 403);

        // Irse con equipos en la mano dejaría al inventario de esta empresa sin custodio real.
        if (!request.KeepInCurrentCompany && employee.Assignments.Any(a => a.Status == AssignmentStatus.Active))
            return TypedResults.Problem(
                "No se puede dar por terminada su relación aquí: aún tiene equipos en su poder. " +
                "Registre primero el acta de devolución.",
                statusCode: 400);

        tenant.SetBypass(true);
        try
        {
            var target = await db.Companies.FirstOrDefaultAsync(c => c.Id == request.TargetCompanyId && c.IsActive, ct);
            if (target is null)
                return TypedResults.Problem("La empresa de destino no existe o está inactiva.", statusCode: 400);

            // La misma persona no puede tener dos fichas en la misma empresa. Se busca por el
            // vínculo de grupo y, a falta de él, por la cédula, que es como la reconoce la gente.
            var yaEsta = await db.Employees
                .Where(e => e.CompanyId == target.Id && e.DeletedAt == null)
                .Where(e => (employee.GroupPersonId != null && e.GroupPersonId == employee.GroupPersonId)
                            || (employee.DocumentId != null && e.DocumentId == employee.DocumentId))
                .Select(e => e.FullName)
                .FirstOrDefaultAsync(ct);

            if (yaEsta is not null)
                return TypedResults.Problem(
                    $"«{yaEsta}» ya está registrada en {target.Name}; no hace falta traspasarla.",
                    statusCode: 400);

            // El vínculo de grupo se crea en el primer traspaso y de ahí en adelante se hereda.
            employee.GroupPersonId ??= Guid.CreateVersion7();

            var copia = new Employee
            {
                CompanyId = target.Id,
                GroupPersonId = employee.GroupPersonId,
                Code = employee.Code,
                FullName = employee.FullName,
                DocumentId = employee.DocumentId,
                Position = employee.Position,
                Department = employee.Department,
                Email = employee.Email,
                Phone = employee.Phone,
                Location = employee.Location,
                Status = EmployeeStatus.Active,
                HireDate = request.HireDate ?? DateOnly.FromDateTime(DateTime.Today)
                // El acceso al portal no se copia: cada empresa decide a quién deja entrar, y el
                // alta de acceso ya sabe enlazar una cuenta existente por su correo.
            };

            db.Employees.Add(copia);

            if (!request.KeepInCurrentCompany)
            {
                employee.Status = EmployeeStatus.Inactive;
                employee.TerminationDate = request.TerminationDate ?? DateOnly.FromDateTime(DateTime.Today);
            }

            await db.SaveChangesAsync(ct);

            db.AuditLogs.Add(new AuditLog
            {
                CompanyId = employee.CompanyId,
                UserId = currentUser.UserId,
                UserName = currentUser.FullName,
                Action = "employee.transfer",
                EntityType = nameof(Employee),
                EntityId = employee.Id,
                Data = JsonSerializer.Serialize(new
                {
                    persona = employee.FullName,
                    destino = target.Name,
                    fichaDestino = copia.Id,
                    cerradaEnOrigen = !request.KeepInCurrentCompany
                }, TransferJson),
                IpAddress = currentUser.IpAddress
            });
            await db.SaveChangesAsync(ct);

            return TypedResults.Ok(new TransferEmployeeResult(
                copia.Id, target.Name, !request.KeepInCurrentCompany));
        }
        finally
        {
            tenant.SetBypass(false);
        }
    }

    /// <summary>Otras fichas de la misma persona en el grupo, para saber dónde más está.</summary>
    private static async Task<IResult> GetElsewhereAsync(
        Guid id, HttpContext http, HelpdeskDbContext db, ITenantContext tenant,
        ICurrentUser currentUser, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new { e.Id, e.GroupPersonId, e.DocumentId })
            .FirstOrDefaultAsync(ct);

        if (employee is null) return TypedResults.NotFound();
        if (employee.GroupPersonId is null && employee.DocumentId is null)
            return TypedResults.Ok(Array.Empty<EmployeeElsewhere>());

        var accesibles = currentUser.IsSuperAdmin ? null : http.User.AccessibleCompanyIds().ToList();

        tenant.SetBypass(true);
        try
        {
            var query = db.Employees.AsNoTracking()
                .Where(e => e.Id != employee.Id && e.DeletedAt == null)
                .Where(e => (employee.GroupPersonId != null && e.GroupPersonId == employee.GroupPersonId)
                            || (employee.DocumentId != null && e.DocumentId == employee.DocumentId));

            if (accesibles is not null) query = query.Where(e => accesibles.Contains(e.CompanyId));

            var items = await query
                .OrderBy(e => e.Company.Name)
                .Select(e => new EmployeeElsewhere(
                    e.Id, e.CompanyId, e.Company.Code, e.Company.Name,
                    e.FullName, e.Position, e.Status,
                    e.Assignments.Count(a => a.Status == AssignmentStatus.Active)))
                .ToListAsync(ct);

            return TypedResults.Ok(items);
        }
        finally
        {
            tenant.SetBypass(false);
        }
    }

    /// <summary>El detalle de auditoría se guarda en camelCase, igual que el resto de la API.</summary>
    private static readonly JsonSerializerOptions TransferJson = new(JsonSerializerDefaults.Web);

    /// <summary>Equipos de la persona. Por defecto sólo los vigentes; con includeHistory=true, también los devueltos.</summary>
    /// <summary>
    /// Da acceso al sistema a una persona ya registrada. La persona y la cuenta son cosas
    /// distintas —una recibe equipos y firma actas, la otra inicia sesión— y esto las une, de modo
    /// que su portal muestre sus propios equipos y tickets. Si ya existe una cuenta con ese correo,
    /// se enlaza en vez de crear otra.
    /// </summary>
    private static async Task<IResult> GrantPortalAccessAsync(
        Guid id, GrantPortalAccessRequest request, HttpContext http, HelpdeskDbContext db,
        IPasswordHasher hasher, ITenantContext tenant, CancellationToken ct)
    {
        var companyId = http.User.CompanyId();

        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (employee is null) return TypedResults.NotFound();

        if (employee.UserId is not null)
            return TypedResults.Problem("Esta persona ya tiene acceso al sistema.", statusCode: 400);

        var email = (request.Email ?? employee.Email)?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email))
            return TypedResults.Problem(
                "Indique el correo con el que entrará; la ficha de la persona no tiene uno.", statusCode: 400);

        tenant.SetBypass(true);
        var user = await db.Users.Include(u => u.Companies).FirstOrDefaultAsync(u => u.Email == email, ct);
        var creada = user is null;

        if (creada)
        {
            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 10)
                return TypedResults.Problem("La contraseña temporal debe tener al menos 10 caracteres.", statusCode: 400);

            user = new User
            {
                Email = email,
                FullName = employee.FullName,
                Phone = employee.Phone,
                PasswordHash = hasher.Hash(request.Password),
                MustChangePassword = true,
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            if (await db.Employees.AnyAsync(e => e.UserId == user!.Id, ct))
                return TypedResults.Problem(
                    $"La cuenta {email} ya está vinculada a otra persona.", statusCode: 400);

            // Se pudo haber desactivado al quitarle el acceso antes; devolverlo debe dejarla usable.
            user!.IsActive = true;
            if (!string.IsNullOrWhiteSpace(request.Password))
            {
                if (request.Password.Length < 10)
                    return TypedResults.Problem(
                        "La contraseña temporal debe tener al menos 10 caracteres.", statusCode: 400);
                user.PasswordHash = hasher.Hash(request.Password);
                user.MustChangePassword = true;
            }
        }

        if (user!.Companies.All(uc => uc.CompanyId != companyId))
        {
            db.UserCompanies.Add(new UserCompany
            {
                UserId = user.Id,
                CompanyId = companyId,
                Role = request.Role,
                IsDefault = user.Companies.Count == 0,
            });
        }

        employee.UserId = user.Id;
        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);

        return TypedResults.Ok(new { userId = user.Id, email, cuentaCreada = creada });
    }

    /// <summary>
    /// Quita el acceso al sistema sin borrar a la persona: su ficha, sus equipos y sus actas
    /// quedan intactos. La cuenta se desactiva y se cierran sus sesiones.
    /// </summary>
    private static async Task<IResult> RevokePortalAccessAsync(
        Guid id, HelpdeskDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (employee is null) return TypedResults.NotFound();
        if (employee.UserId is not { } userId)
            return TypedResults.Problem("Esta persona no tiene acceso al sistema.", statusCode: 400);

        tenant.SetBypass(true);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is not null && !user.IsSuperAdmin)
        {
            user.IsActive = false;
            var sesiones = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
            foreach (var sesion in sesiones) sesion.RevokedAt = DateTimeOffset.UtcNow;
        }

        employee.UserId = null;
        await db.SaveChangesAsync(ct);
        tenant.SetBypass(false);

        return TypedResults.NoContent();
    }

    private static void Apply(Employee employee, UpsertEmployeeRequest request)
    {
        employee.FullName = request.FullName.Trim();
        employee.Code = Clean(request.Code);
        employee.DocumentId = Clean(request.DocumentId);
        employee.Position = Clean(request.Position);
        employee.Department = Clean(request.Department);
        employee.Email = Clean(request.Email)?.ToLowerInvariant();
        employee.Phone = Clean(request.Phone);
        employee.Location = Clean(request.Location);
        employee.Status = request.Status;
        employee.HireDate = request.HireDate;
        employee.TerminationDate = request.TerminationDate;
    }

    /// <summary>Un campo que se deja vacío en el formulario se guarda como nulo, no como cadena vacía.</summary>
    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Proyección compartida por el listado y el detalle. Recibe el contexto porque cuenta
    /// tickets abiertos, que no cuelgan de la navegación del empleado.
    /// </summary>
    private static Expression<Func<Employee, EmployeeDto>> Project(HelpdeskDbContext db) => e => new EmployeeDto(
        e.Id, e.FullName, e.Code, e.DocumentId, e.Position, e.Department, e.Email, e.Phone,
        e.Location, e.Status, e.HireDate, e.TerminationDate,
        e.UserId, e.User != null ? e.User.Email : null,
        e.Assignments.Count(a => a.Status == AssignmentStatus.Active),
        db.Tickets.Count(t => t.RequesterEmployeeId == e.Id &&
                              t.Status != TicketStatus.Closed && t.Status != TicketStatus.Cancelled));

    private static async Task<IResult> GetAssetsAsync(Guid id, HelpdeskDbContext db, bool? includeHistory, CancellationToken ct)
    {
        var query = db.AssetAssignments.AsNoTracking().Where(a => a.EmployeeId == id);
        if (includeHistory != true) query = query.Where(a => a.Status == AssignmentStatus.Active);

        var items = await query
            .OrderByDescending(a => a.AssignedAt)
            .Select(AssetEndpoints.ProjectAssignment)
            .ToListAsync(ct);

        return TypedResults.Ok(items);
    }
}


/// <summary>
/// Alta de acceso al sistema para una persona ya registrada. Si no se indica correo se usa el de
/// su ficha; la contraseña sólo hace falta cuando la cuenta no existe todavía.
/// </summary>
public record GrantPortalAccessRequest(
    string? Email = null,
    string? Password = null,
    CompanyRole Role = CompanyRole.Employee);
