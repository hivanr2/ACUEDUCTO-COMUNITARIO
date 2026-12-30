using Microsoft.Data.SqlClient;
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

        // Se dice a dónde se va a conectar ANTES de intentarlo: con una instancia mal escrita la
        // conexión tarda en fallar y la consola quedaba en blanco sin decir qué estaba esperando.
        var conexion = db.Database.GetDbConnection();
        var cadena = new SqlConnectionStringBuilder(conexion.ConnectionString);
        log.LogInformation("Conectando a SQL Server {Servidor}, base {Base}", cadena.DataSource, cadena.InitialCatalog);

        try
        {
            var pendientes = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            if (pendientes.Count == 0)
            {
                log.LogInformation("Base de datos al día");
                return;
            }

            log.LogInformation("Aplicando {Cantidad} migraciones: {Migraciones}", pendientes.Count, string.Join(", ", pendientes));
            await db.Database.MigrateAsync(ct);
            log.LogInformation("Migraciones aplicadas");
            await SembrarCatalogosAsync(servicios, log, ct);
        }
        catch (SqlException ex)
        {
            log.LogCritical(
                "No se pudo preparar la base de datos en {Servidor}: {Mensaje} " +
                "(revise ConnectionStrings:Acueducto en appsettings.json; con una instancia con nombre, " +
                "la barra va doble en JSON y el servicio SQL Server Browser debe estar corriendo)",
                cadena.DataSource, ex.Message);
            throw;
        }
    }

    /// <summary>
    /// Después de una migración, pone al día los catálogos con los que nace todo acueducto (conceptos del
    /// sistema, categorías de consumo, medios de pago): un acueducto creado antes de que existieran los
    /// recibe aquí. Cada acueducto en su propio ámbito, porque el acueducto en contexto se fija una vez.
    /// </summary>
    private static async Task SembrarCatalogosAsync(IServiceProvider servicios, ILogger log, CancellationToken ct)
    {
        List<int> ids;
        using (var scope = servicios.CreateScope())
            ids = await scope.ServiceProvider.GetRequiredService<AcueductoDbContext>().AcueductosSet
                .Where(a => a.Activo).Select(a => a.Id).ToListAsync(ct);

        foreach (var id in ids)
        {
            using var scope = servicios.CreateScope();
            var mediador = scope.ServiceProvider.GetRequiredService<Aplicacion.Comun.IMediador>();
            try
            {
                var agregados = await mediador.EnviarAsync(new Aplicacion.Acueductos.SembrarCatalogos(id), ct);
                if (agregados > 0) log.LogInformation("Acueducto {Id}: {Cantidad} elementos de catálogo agregados", id, agregados);
            }
            catch (DbUpdateException ex)
            {
                // Api, Web y Trabajos arrancan juntos y los tres ven la migración recién aplicada: el que
                // llega segundo choca con el índice único de lo que el primero acaba de insertar (30/12/2026).
                log.LogInformation("Acueducto {Id}: los catálogos ya los sembró otro proceso a la vez ({Mensaje})", id, ex.InnerException?.Message ?? ex.Message);
            }
        }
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
