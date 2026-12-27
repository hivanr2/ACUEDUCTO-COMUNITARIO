using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Seguridad;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Auditoria;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Pruebas.Soporte;

/// <summary>Reloj fijo para que los hashes de auditoría sean reproducibles.</summary>
public sealed class RelojFijo(DateTime ahora) : IReloj
{
    public DateTime AhoraUtc { get; set; } = ahora;
}

public sealed class UsuarioDePrueba(string id) : IUsuarioActual
{
    public string? UsuarioId => id;
    public string? Correo => id + "@prueba.local";
    public string? Rol => Roles.Administrador;
    public bool TienePermiso(string recurso, string accion) => true;
}

/// <summary>
/// Una base SQLite en memoria compartida por varios DbContext, cada uno con su propio
/// acueducto actual, para probar las barreras 1 y 2 sin SQL Server. La barrera 3 (RLS)
/// se prueba con Testcontainers en PruebasSqlServer.
/// </summary>
public sealed class BaseDePrueba : IDisposable
{
    private readonly SqliteConnection _conexion = new("DataSource=:memory:");
    public RelojFijo Reloj { get; } = new(new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc));

    public BaseDePrueba()
    {
        _conexion.Open();
        using var db = Crear(new AcueductoActual());
        db.Database.EnsureCreated();
    }

    public AcueductoDbContext Crear(IAcueductoActual actual, string usuario = "prueba")
    {
        var opciones = new DbContextOptionsBuilder<AcueductoDbContext>()
            .UseSqlite(_conexion)
            .AddInterceptors(
                new InterceptorSesionSql(actual),
                new InterceptorAislamientoEscritura(actual),
                new InterceptorAuditoria(actual, new UsuarioDePrueba(usuario), Reloj))
            .Options;
        return new AcueductoDbContext(opciones, actual);
    }

    public AcueductoDbContext CrearPara(int acueductoId, string usuario = "prueba")
    {
        var actual = new AcueductoActual();
        actual.Fijar(acueductoId);
        return Crear(actual, usuario);
    }

    public void Dispose() => _conexion.Dispose();
}
