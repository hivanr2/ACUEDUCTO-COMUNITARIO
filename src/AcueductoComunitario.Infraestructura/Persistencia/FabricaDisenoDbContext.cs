using AcueductoComunitario.Aplicacion.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AcueductoComunitario.Infraestructura.Persistencia;

/// <summary>
/// Usada solo por las herramientas de EF Core (dotnet ef migrations add). No abre conexión:
/// la cadena puede apuntar a un servidor inexistente mientras solo se generen migraciones.
/// </summary>
public sealed class FabricaDisenoDbContext : IDesignTimeDbContextFactory<AcueductoDbContext>
{
    public AcueductoDbContext CreateDbContext(string[] args)
    {
        var cadena = Environment.GetEnvironmentVariable("ConnectionStrings__Acueducto")
                     ?? "Server=localhost;Database=AcueductoComunitario;Trusted_Connection=True;TrustServerCertificate=True";
        var opciones = new DbContextOptionsBuilder<AcueductoDbContext>()
            .UseSqlServer(cadena, sql => sql.MigrationsAssembly(typeof(AcueductoDbContext).Assembly.FullName))
            .Options;
        return new AcueductoDbContext(opciones, new AcueductoSinContexto());
    }

    private sealed class AcueductoSinContexto : IAcueductoActual
    {
        public int? AcueductoId => null;
        public bool EsProveedor => false;
        public void Fijar(int acueductoId, bool esProveedor = false) { }
    }
}
