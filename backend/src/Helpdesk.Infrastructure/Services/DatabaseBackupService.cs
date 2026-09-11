using System.Diagnostics;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using Helpdesk.Infrastructure.Options;
using Helpdesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Helpdesk.Infrastructure.Services;

public interface IDatabaseBackupService
{
    /// <summary>
    /// Deja anotado el respaldo y lo genera en segundo plano. Devuelve el id para poder consultar
    /// cómo va: un volcado puede tardar más de lo que conviene tener esperando a una petición web.
    /// </summary>
    Task<BackupRun> StartAsync(Guid? userId, string? userName, CancellationToken ct = default);

    /// <summary>Abre el respaldo ya descifrado, listo para <c>pg_restore</c>.</summary>
    Task<Stream?> OpenAsync(BackupRun run, CancellationToken ct = default);

    /// <summary>Indica si el contenedor tiene con qué generar respaldos.</summary>
    Task<(bool Ok, string Detail)> CheckToolingAsync(CancellationToken ct = default);
}

public class DatabaseBackupService(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    IOptions<AppOptions> appOptions,
    ILogger<DatabaseBackupService> logger) : IDatabaseBackupService
{
    /// <summary>Carpeta del almacén donde viven los respaldos.</summary>
    private const string Folder = "respaldos";

    public async Task<BackupRun> StartAsync(Guid? userId, string? userName, CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDbContext>();

        var enCurso = await db.BackupRuns.AnyAsync(r => r.Status == BackupStatus.Running, ct);
        if (enCurso)
            throw new InvalidOperationException("Ya hay un respaldo en curso. Espere a que termine.");

        var run = new BackupRun
        {
            FileName = $"custodia-{DateTimeOffset.UtcNow:yyyy-MM-dd_HHmm}.dump",
            RequestedByUserId = userId,
            RequestedByName = userName,
        };

        db.BackupRuns.Add(run);
        await db.SaveChangesAsync(ct);

        // Se corre fuera de la petición y con su propio token: si el usuario cierra el navegador
        // el respaldo debe terminar igual.
        _ = Task.Run(() => RunAsync(run.Id), CancellationToken.None);

        return run;
    }

    private async Task RunAsync(Guid runId)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();

        var run = await db.BackupRuns.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == runId);
        if (run is null) return;

        var crudo = Path.GetTempFileName();
        var cifrado = Path.GetTempFileName();

        try
        {
            var (tablas, _) = await DumpAsync(crudo);

            await using (var entrada = File.OpenRead(crudo))
            await using (var salida = File.Create(cifrado))
                await BackupCipher.EncryptAsync(entrada, salida, EncryptionKey());

            await using (var subir = File.OpenRead(cifrado))
                run.StoragePath = await storage.SaveAsync(subir, Folder, run.FileName + ".enc");

            run.SizeBytes = new FileInfo(cifrado).Length;
            run.TableCount = tablas;
            run.Status = BackupStatus.Completed;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falló el respaldo {RunId}", runId);
            run.Status = BackupStatus.Failed;
            run.Error = Resumir(ex.Message);
        }
        finally
        {
            run.FinishedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            Borrar(crudo);
            Borrar(cifrado);
        }
    }

    public async Task<Stream?> OpenAsync(BackupRun run, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(run.StoragePath)) return null;

        using var scope = scopes.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();

        await using var guardado = await storage.TryOpenReadAsync(run.StoragePath, ct);
        if (guardado is null) return null;

        // El descifrado va a un archivo temporal que se borra solo al cerrarse: el volcado puede
        // pesar más de lo que conviene tener en memoria mientras el navegador lo baja.
        var salida = new FileStream(
            Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None,
            bufferSize: 64 * 1024, FileOptions.DeleteOnClose | FileOptions.Asynchronous);

        await BackupCipher.DecryptAsync(guardado, salida, EncryptionKey(), ct);
        salida.Position = 0;
        return salida;
    }

    public async Task<(bool Ok, string Detail)> CheckToolingAsync(CancellationToken ct = default)
    {
        try
        {
            var (code, salida, error) = await EjecutarAsync("pg_dump", ["--version"], null, ct);
            return code == 0
                ? (true, salida.Trim())
                : (false, Resumir(string.IsNullOrWhiteSpace(error) ? salida : error));
        }
        catch (Exception ex)
        {
            return (false, Resumir(ex.Message));
        }
    }

    /// <summary>Vuelca la base en formato comprimido de Postgres y cuenta las tablas con datos.</summary>
    private async Task<(int Tables, long Bytes)> DumpAsync(string destino)
    {
        var cadena = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Falta la cadena de conexión.");
        var cs = new NpgsqlConnectionStringBuilder(cadena);

        string[] argumentos =
        [
            "--host", cs.Host ?? "localhost",
            "--port", cs.Port.ToString(),
            "--username", cs.Username ?? "postgres",
            "--dbname", cs.Database ?? "postgres",
            "--format", "custom",
            "--no-owner",
            "--no-privileges",
            "--file", destino,
        ];

        // La contraseña va por el entorno del proceso: en los argumentos quedaría visible en la
        // lista de procesos del contenedor.
        var entorno = new Dictionary<string, string?> { ["PGPASSWORD"] = cs.Password };

        var (code, _, error) = await EjecutarAsync("pg_dump", argumentos, entorno);
        if (code != 0)
            throw new InvalidOperationException($"pg_dump terminó con código {code}: {Resumir(error)}");

        var bytes = new FileInfo(destino).Length;
        if (bytes == 0) throw new InvalidOperationException("pg_dump no escribió nada.");

        // Un volcado que no se puede leer no es un respaldo: se verifica antes de darlo por bueno.
        var (listCode, listado, listError) = await EjecutarAsync("pg_restore", ["--list", destino], null);
        if (listCode != 0)
            throw new InvalidOperationException($"El volcado no se pudo verificar: {Resumir(listError)}");

        var tablas = listado.Split('\n').Count(l => l.Contains("TABLE DATA", StringComparison.Ordinal));
        return (tablas, bytes);
    }

    private static async Task<(int Code, string Output, string Error)> EjecutarAsync(
        string archivo, string[] argumentos, IDictionary<string, string?>? entorno,
        CancellationToken ct = default)
    {
        var info = new ProcessStartInfo(archivo)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (var argumento in argumentos) info.ArgumentList.Add(argumento);
        if (entorno is not null)
            foreach (var (clave, valor) in entorno) info.Environment[clave] = valor;

        using var proceso = Process.Start(info)
            ?? throw new InvalidOperationException($"No se pudo ejecutar {archivo}.");

        var salida = proceso.StandardOutput.ReadToEndAsync(ct);
        var error = proceso.StandardError.ReadToEndAsync(ct);
        await proceso.WaitForExitAsync(ct);

        return (proceso.ExitCode, await salida, await error);
    }

    private byte[] EncryptionKey()
    {
        var configurada = appOptions.Value.EncryptionKey;
        if (string.IsNullOrWhiteSpace(configurada))
            throw new InvalidOperationException("Falta App:EncryptionKey para cifrar el respaldo.");

        var clave = Convert.FromBase64String(configurada);
        if (clave.Length != 32)
            throw new InvalidOperationException("App:EncryptionKey debe ser de 32 bytes en base64.");

        return clave;
    }

    /// <summary>Deja el mensaje en algo que quepa en la pantalla y en la columna de la base.</summary>
    private static string Resumir(string? mensaje)
    {
        var texto = (mensaje ?? string.Empty).Trim();
        return texto.Length <= 500 ? texto : texto[..500];
    }

    private static void Borrar(string ruta)
    {
        try { if (File.Exists(ruta)) File.Delete(ruta); }
        catch (IOException) { /* el temporal lo recoge el sistema */ }
    }
}
