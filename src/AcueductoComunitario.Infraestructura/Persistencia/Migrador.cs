using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AcueductoComunitario.Infraestructura.Persistencia;

/// <summary>
/// Aplica las migraciones pendientes al arrancar Api, Web y Trabajos, y en el instalador.
/// La política de Row-Level Security y el trigger de la bitácora viajan como migración
/// (MigracionSeguridadFilas), así que toda base queda igual, en nube y en local.
/// </summary>
public static class Migrador
{
    public static async Task MigrarAsync(IServiceProvider servicios, CancellationToken ct = default)
    {
        using var scope = servicios.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AcueductoDbContext>();
        var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Migrador");

        if (!db.Database.IsSqlServer())
        {
            await db.Database.EnsureCreatedAsync(ct);
            return;
        }

        var pendientes = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        if (pendientes.Count == 0)
        {
            log.LogInformation("Base de datos al día");
            return;
        }

        log.LogInformation("Aplicando {Cantidad} migraciones: {Migraciones}", pendientes.Count, string.Join(", ", pendientes));
        await db.Database.MigrateAsync(ct);
    }

    /// <summary>Script de RLS y bitácora, embebido en el ensamblado; se aplica por lotes (GO).</summary>
    public static IEnumerable<string> LotesSeguridadFilas()
    {
        using var stream = typeof(AcueductoDbContext).Assembly.GetManifestResourceStream("rls.sql")!;
        using var lector = new StreamReader(stream);
        var sql = lector.ReadToEnd();
        foreach (var lote in sql.Split("\nGO", StringSplitOptions.RemoveEmptyEntries))
            if (!string.IsNullOrWhiteSpace(lote)) yield return lote.Trim();
    }
}
