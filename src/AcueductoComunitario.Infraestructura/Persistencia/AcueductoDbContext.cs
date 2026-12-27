using System.Linq.Expressions;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Auditoria;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Dominio.Seguridad;
using AcueductoComunitario.Infraestructura.Identidad;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Infraestructura.Persistencia;

/// <summary>
/// Segunda barrera del aislamiento: filtro global por AcueductoId en toda entidad IDeAcueducto.
/// El acueducto actual se lee en cada consulta (no al construir el contexto), así que un
/// DbContext reutilizado por un trabajo que cambia de acueducto filtra bien.
/// </summary>
public class AcueductoDbContext(DbContextOptions<AcueductoDbContext> opciones, IAcueductoActual acueductoActual)
    : IdentityDbContext<Usuario>(opciones), IUnidadDeTrabajo
{
    public IAcueductoActual AcueductoActual { get; } = acueductoActual;

    public DbSet<Acueducto> AcueductosSet => Set<Acueducto>();
    public DbSet<Licencia> LicenciasSet => Set<Licencia>();
    public DbSet<UsuarioAcueducto> UsuariosAcueductoSet => Set<UsuarioAcueducto>();
    public DbSet<Permiso> PermisosSet => Set<Permiso>();
    public DbSet<AutorizacionDatos> AutorizacionesDatosSet => Set<AutorizacionDatos>();
    public DbSet<PoliticaTratamiento> PoliticasTratamientoSet => Set<PoliticaTratamiento>();
    public DbSet<RegistroAuditoria> AuditoriaSet => Set<RegistroAuditoria>();
    public DbSet<RefreshToken> RefreshTokensSet => Set<RefreshToken>();

    // IUnidadDeTrabajo
    public IQueryable<Acueducto> Acueductos => AcueductosSet;
    public IQueryable<Licencia> Licencias => LicenciasSet;
    public IQueryable<UsuarioAcueducto> UsuariosAcueducto => UsuariosAcueductoSet;
    public IQueryable<Permiso> Permisos => PermisosSet;
    public IQueryable<AutorizacionDatos> AutorizacionesDatos => AutorizacionesDatosSet;
    public IQueryable<PoliticaTratamiento> PoliticasTratamiento => PoliticasTratamientoSet;
    public IQueryable<RegistroAuditoria> Auditoria => AuditoriaSet;

    public void Agregar<T>(T entidad) where T : class => Add(entidad);
    public void Eliminar<T>(T entidad) where T : class => Remove(entidad);
    public Task<int> GuardarAsync(CancellationToken ct = default) => SaveChangesAsync(ct);

    protected override void OnModelCreating(ModelBuilder modelo)
    {
        base.OnModelCreating(modelo);
        modelo.ApplyConfigurationsFromAssembly(typeof(AcueductoDbContext).Assembly);

        foreach (var entidad in modelo.Model.GetEntityTypes())
        {
            if (typeof(IDeAcueducto).IsAssignableFrom(entidad.ClrType))
            {
                var parametro = Expression.Parameter(entidad.ClrType, "e");
                var acueductoId = Expression.Property(parametro, nameof(IDeAcueducto.AcueductoId));
                var actual = Expression.Property(Expression.Constant(this), nameof(FiltroAcueductoId));
                var filtro = Expression.Lambda(Expression.Equal(acueductoId, actual), parametro);
                modelo.Entity(entidad.ClrType).HasQueryFilter(filtro);
                modelo.Entity(entidad.ClrType).HasIndex(nameof(IDeAcueducto.AcueductoId));
            }

            if (typeof(Entidad).IsAssignableFrom(entidad.ClrType))
            {
                modelo.Entity(entidad.ClrType).Property(nameof(Entidad.Version)).IsRowVersion();
            }
        }
    }

    /// <summary>
    /// Valor que usa el filtro global. Es una propiedad (no una captura) para que EF Core la
    /// evalúe en cada consulta. Sin acueducto en contexto, el filtro no devuelve nada:
    /// el Proveedor debe fijar un acueducto antes de leer datos de negocio.
    /// </summary>
    public int FiltroAcueductoId => AcueductoActual.AcueductoId ?? -1;
}
