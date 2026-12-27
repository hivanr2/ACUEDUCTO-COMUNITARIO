using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Auditoria;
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

    void Agregar<T>(T entidad) where T : class;
    void Eliminar<T>(T entidad) where T : class;
    Task<int> GuardarAsync(CancellationToken ct = default);
}
