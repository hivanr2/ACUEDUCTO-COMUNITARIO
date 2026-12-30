using System.Linq.Expressions;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Auditoria;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Recaudo;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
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

    // Fase 1 · ciclo comercial
    public DbSet<Suscriptor> SuscriptoresSet => Set<Suscriptor>();
    public DbSet<Predio> PrediosSet => Set<Predio>();
    public DbSet<Ruta> RutasSet => Set<Ruta>();
    public DbSet<Medidor> MedidoresSet => Set<Medidor>();
    public DbSet<PredioMedidor> PrediosMedidoresSet => Set<PredioMedidor>();
    public DbSet<Tarifa> TarifasSet => Set<Tarifa>();
    public DbSet<Concepto> ConceptosSet => Set<Concepto>();
    public DbSet<Periodo> PeriodosSet => Set<Periodo>();
    public DbSet<Lectura> LecturasSet => Set<Lectura>();
    public DbSet<Consumo> ConsumosSet => Set<Consumo>();
    public DbSet<CategoriaConsumo> CategoriasConsumoSet => Set<CategoriaConsumo>();
    public DbSet<Factura> FacturasSet => Set<Factura>();
    public DbSet<FacturaDetalle> FacturasDetallesSet => Set<FacturaDetalle>();
    public DbSet<NotaAjuste> NotasAjusteSet => Set<NotaAjuste>();
    public DbSet<EnvioFactura> EnviosFacturaSet => Set<EnvioFactura>();
    public DbSet<MedioPago> MediosPagoSet => Set<MedioPago>();
    public DbSet<CajaSesion> CajasSesionesSet => Set<CajaSesion>();
    public DbSet<Pago> PagosSet => Set<Pago>();
    public DbSet<PagoAplicacion> PagosAplicacionesSet => Set<PagoAplicacion>();

    // IUnidadDeTrabajo
    public IQueryable<Acueducto> Acueductos => AcueductosSet;
    public IQueryable<Licencia> Licencias => LicenciasSet;
    public IQueryable<UsuarioAcueducto> UsuariosAcueducto => UsuariosAcueductoSet;
    public IQueryable<Permiso> Permisos => PermisosSet;
    public IQueryable<AutorizacionDatos> AutorizacionesDatos => AutorizacionesDatosSet;
    public IQueryable<PoliticaTratamiento> PoliticasTratamiento => PoliticasTratamientoSet;
    public IQueryable<RegistroAuditoria> Auditoria => AuditoriaSet;
    public IQueryable<Suscriptor> Suscriptores => SuscriptoresSet;
    public IQueryable<Predio> Predios => PrediosSet;
    public IQueryable<Ruta> Rutas => RutasSet;
    public IQueryable<Medidor> Medidores => MedidoresSet;
    public IQueryable<PredioMedidor> PrediosMedidores => PrediosMedidoresSet;
    public IQueryable<Tarifa> Tarifas => TarifasSet;
    public IQueryable<Concepto> Conceptos => ConceptosSet;
    public IQueryable<Periodo> Periodos => PeriodosSet;
    public IQueryable<Lectura> Lecturas => LecturasSet;
    public IQueryable<Consumo> Consumos => ConsumosSet;
    public IQueryable<CategoriaConsumo> CategoriasConsumo => CategoriasConsumoSet;
    public IQueryable<Factura> Facturas => FacturasSet;
    public IQueryable<FacturaDetalle> FacturasDetalles => FacturasDetallesSet;
    public IQueryable<NotaAjuste> NotasAjuste => NotasAjusteSet;
    public IQueryable<EnvioFactura> EnviosFactura => EnviosFacturaSet;
    public IQueryable<MedioPago> MediosPago => MediosPagoSet;
    public IQueryable<CajaSesion> CajasSesiones => CajasSesionesSet;
    public IQueryable<Pago> Pagos => PagosSet;
    public IQueryable<PagoAplicacion> PagosAplicaciones => PagosAplicacionesSet;

    public void Agregar<T>(T entidad) where T : class => Add(entidad);
    public void Eliminar<T>(T entidad) where T : class => Remove(entidad);
    public Task<int> GuardarAsync(CancellationToken ct = default) => SaveChangesAsync(ct);

    public Task EjecutarEnTransaccionAsync(Func<CancellationToken, Task> accion, CancellationToken ct = default)
    {
        // Con EnableRetryOnFailure, una transacción iniciada a mano tiene que ir dentro de la estrategia
        // de ejecución; si no, EF se niega ("The configured execution strategy does not support user-initiated transactions").
        var estrategia = Database.CreateExecutionStrategy();
        return estrategia.ExecuteAsync(async () =>
        {
            if (Database.CurrentTransaction is not null)
            {
                await accion(ct);
                return;
            }
            await using var transaccion = await Database.BeginTransactionAsync(ct);
            await accion(ct);
            await transaccion.CommitAsync(ct);
        });
    }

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
