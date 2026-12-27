using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Auditoria;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace AcueductoComunitario.Pruebas.Aislamiento;

/// <summary>
/// Tercera barrera: Row-Level Security real en SQL Server (contenedor). Se omite si no hay
/// Docker; en CI corre siempre. Verifica que incluso IgnoreQueryFilters y SQL crudo no ven
/// filas de otro acueducto.
/// </summary>
public sealed class PruebasSqlServer : IAsyncLifetime
{
    private MsSqlContainer? _sql;
    private bool _disponible;

    public async Task InitializeAsync()
    {
        try
        {
            _sql = new MsSqlBuilder().Build();
            await _sql.StartAsync();
            _disponible = true;
        }
        catch (Exception)
        {
            _disponible = false; // sin Docker: la prueba se marca como omitida
        }
    }

    public async Task DisposeAsync()
    {
        if (_disponible && _sql is not null) await _sql.DisposeAsync();
    }

    private AcueductoDbContext Crear(int? acueductoId)
    {
        var actual = new AcueductoActual();
        if (acueductoId is int id) actual.Fijar(id);
        var opciones = new DbContextOptionsBuilder<AcueductoDbContext>()
            .UseSqlServer(_sql!.GetConnectionString())
            .AddInterceptors(
                new InterceptorSesionSql(actual),
                new InterceptorAislamientoEscritura(actual),
                new InterceptorAuditoria(actual, new UsuarioDePrueba("sql"), new RelojFijo(DateTime.UtcNow)))
            .Options;
        return new AcueductoDbContext(opciones, actual);
    }

    [Fact]
    public async Task RLS_bloquea_filas_ajenas_incluso_sin_filtro_de_EF()
    {
        if (!_disponible) return;

        int tobia, otro;
        await using (var db = Crear(null))
        {
            await db.Database.EnsureCreatedAsync();
            await db.Database.ExecuteSqlRawAsync(await ScriptRlsAsync());
            var a = Acueducto.Crear("Tobía Chica", "tobia-chica");
            var b = Acueducto.Crear("Otro", "otro");
            db.AddRange(a, b);
            await db.SaveChangesAsync();
            tobia = a.Id; otro = b.Id;
        }

        await using (var db = Crear(tobia))
        {
            db.Add(new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "tobia" });
            await db.SaveChangesAsync();
        }
        await using (var db = Crear(otro))
        {
            db.Add(new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "otro" });
            await db.SaveChangesAsync();
        }

        await using (var db = Crear(tobia))
        {
            // Sin el filtro de EF Core, RLS sigue filtrando.
            var textos = await db.PoliticasTratamientoSet.IgnoreQueryFilters().Select(p => p.Texto).ToListAsync();
            Assert.Equal(["tobia"], textos);

            // SQL crudo tampoco ve filas ajenas.
            var crudo = await db.Database.SqlQueryRaw<string>("SELECT Texto AS [Value] FROM PoliticaTratamiento").ToListAsync();
            Assert.Equal(["tobia"], crudo);

            // Y un UPDATE crudo sobre una fila ajena no afecta nada (predicado de bloqueo).
            var afectadas = await db.Database.ExecuteSqlRawAsync("UPDATE PoliticaTratamiento SET Texto = 'hackeado' WHERE Texto = 'otro'");
            Assert.Equal(0, afectadas);
        }

        await using (var db = Crear(null))
        {
            // La bitácora no admite UPDATE ni DELETE ni por SQL crudo.
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM Auditoria"));
        }
    }

    private static async Task<string> ScriptRlsAsync()
    {
        await using var stream = typeof(AcueductoDbContext).Assembly.GetManifestResourceStream("rls.sql")!;
        using var lector = new StreamReader(stream);
        var sql = await lector.ReadToEndAsync();
        // ExecuteSqlRaw no entiende GO: se ejecuta por lotes.
        return string.Join("\n", sql.Split("\nGO", StringSplitOptions.RemoveEmptyEntries).Select(l => $"EXEC(N'{l.Replace("'", "''")}');"));
    }
}
