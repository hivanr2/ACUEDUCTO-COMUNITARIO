using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Auditoria;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Recaudo;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Dominio.Seguridad;

namespace AcueductoComunitario.Aplicacion.Comun;

/// <summary>
/// Puerta de la capa de aplicación hacia la persistencia. La infraestructura la implementa
/// con EF Core; las consultas de negocio ya llegan filtradas por acueducto.
/// </summary>
public interface IUnidadDeTrabajo
{
    IQueryable<Acueducto> Acueductos { get; }
    IQueryable<Licencia> Licencias { get; }
    IQueryable<UsuarioAcueducto> UsuariosAcueducto { get; }
    IQueryable<Permiso> Permisos { get; }
    IQueryable<AutorizacionDatos> AutorizacionesDatos { get; }
    IQueryable<PoliticaTratamiento> PoliticasTratamiento { get; }
    IQueryable<RegistroAuditoria> Auditoria { get; }

    // Fase 1 · ciclo comercial
    IQueryable<Suscriptor> Suscriptores { get; }
    IQueryable<Predio> Predios { get; }
    IQueryable<Ruta> Rutas { get; }
    IQueryable<Medidor> Medidores { get; }
    IQueryable<PredioMedidor> PrediosMedidores { get; }
    IQueryable<Tarifa> Tarifas { get; }
    IQueryable<Concepto> Conceptos { get; }
    IQueryable<Periodo> Periodos { get; }
    IQueryable<Lectura> Lecturas { get; }
    IQueryable<Consumo> Consumos { get; }
    IQueryable<CategoriaConsumo> CategoriasConsumo { get; }
    IQueryable<Factura> Facturas { get; }
    IQueryable<FacturaDetalle> FacturasDetalles { get; }
    IQueryable<NotaAjuste> NotasAjuste { get; }
    IQueryable<EnvioFactura> EnviosFactura { get; }
    IQueryable<MedioPago> MediosPago { get; }
    IQueryable<CajaSesion> CajasSesiones { get; }
    IQueryable<Pago> Pagos { get; }
    IQueryable<PagoAplicacion> PagosAplicaciones { get; }

    void Agregar<T>(T entidad) where T : class;
    void Eliminar<T>(T entidad) where T : class;
    Task<int> GuardarAsync(CancellationToken ct = default);

    /// <summary>
    /// Corre la acción dentro de una transacción (todo o nada) y con la estrategia de reintentos del
    /// proveedor. Para lo que escribe varias filas que no pueden quedar a medias: numerar y emitir una
    /// factura, aplicar un pago a varias facturas, cerrar una caja.
    /// </summary>
    Task EjecutarEnTransaccionAsync(Func<CancellationToken, Task> accion, CancellationToken ct = default);
}
