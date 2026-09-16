using System.Text;
using System.Text.Json.Serialization;
using Helpdesk.Api.Auth;
using Helpdesk.Api.Common;
using Helpdesk.Api.Endpoints;
using Helpdesk.Domain.Abstractions;
using Helpdesk.Infrastructure;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddHelpdeskInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddHttpClient("chat", client => client.Timeout = TimeSpan.FromSeconds(15));

builder.Services.Configure<JsonOptions>(options =>
{
    // Los enums viajan como texto y los nulos se escriben explícitamente: un campo ausente
    // y un campo nulo significan lo mismo, y omitirlos complica a cualquier cliente tipado.
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
    throw new InvalidOperationException("Falta Jwt:Key o es demasiado corta (mínimo 32 caracteres). Configúrela con la variable de entorno Jwt__Key.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    })
    .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationOptions.Scheme, _ => { });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Member, policy => policy
        .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireClaim(Helpdesk.Infrastructure.Services.HelpdeskClaims.CompanyId))
    .AddPolicy(Policies.Technician, policy => policy
        .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            context.User.IsInRole("SuperAdmin") ||
            context.User.IsInRole("Technician") ||
            context.User.IsInRole("CompanyAdmin")))
    .AddPolicy(Policies.CompanyAdmin, policy => policy
        .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            context.User.IsInRole("SuperAdmin") || context.User.IsInRole("CompanyAdmin")))
    .AddPolicy(Policies.SuperAdmin, policy => policy
        .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireRole("SuperAdmin"))
    .AddPolicy(Policies.ApiKeyRead, policy => policy
        .AddAuthenticationSchemes(ApiKeyAuthenticationOptions.Scheme)
        .RequireAuthenticatedUser())
    .AddPolicy(Policies.ApiKeyWrite, policy => policy
        .AddAuthenticationSchemes(ApiKeyAuthenticationOptions.Scheme)
        .RequireAuthenticatedUser()
        .RequireClaim("scope", "tickets:write"));

var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(corsOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Helpdesk & Gestión de Equipos",
        Version = "v1",
        Description = "Inventario multiempresa, actas de entrega/devolución y mesa de ayuda."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Token JWT obtenido en /api/auth/login"
    });

    options.AddSecurityDefinition(ApiKeyAuthenticationOptions.Scheme, new OpenApiSecurityScheme
    {
        Name = ApiKeyAuthenticationOptions.HeaderName,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Clave de la API pública (/api/public/v1)"
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

await InitializeDatabaseAsync(app);

app.UseExceptionHandler();
app.UseSerilogRequestLogging();
app.UseCors();
app.UseAuthentication();
app.UseTenantResolution();
app.UseAuthorization();

if (app.Configuration.GetValue<bool>("App:EnableSwagger", true))
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "Helpdesk API v1"));
}

app.MapGet("/health", () => Results.Ok(new { status = "ok", at = DateTimeOffset.UtcNow })).AllowAnonymous();

app.MapAuthEndpoints();
app.MapAdminEndpoints();
app.MapEmployeeEndpoints();
app.MapAssetEndpoints();
app.MapLocationEndpoints();
app.MapActaEndpoints();
app.MapSignatureEndpoints();
app.MapDigitalAssetEndpoints();
app.MapBackupEndpoints();
app.MapTicketEndpoints();
app.MapDashboardEndpoints();
app.MapIntegrationEndpoints();
app.MapPublicApiEndpoints();
app.MapChatWebhookEndpoints();

app.Run();

/// <summary>Aplica las migraciones pendientes y siembra los datos base al arrancar.</summary>
static async Task InitializeDatabaseAsync(WebApplication app)
{
    if (!app.Configuration.GetValue("App:MigrateOnStartup", true)) return;

    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetBypass(true);
        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDbContext>();
        await db.Database.MigrateAsync();

        var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
        await seeder.SeedAsync(
            app.Configuration["App:AdminEmail"] ?? "admin@icargy.local",
            app.Configuration["App:AdminPassword"] ?? "Cambiar.Esta.Clave.2026");
    }
    catch (Exception ex)
    {
        logger.LogCritical(ex, "No se pudo inicializar la base de datos");
        throw;
    }
}

/// <summary>Punto de entrada expuesto para las pruebas de integración.</summary>
public partial class Program;
