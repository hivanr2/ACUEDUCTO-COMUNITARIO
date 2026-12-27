using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Seguridad;

/// <summary>
/// Pertenencia de un usuario a un acueducto con un rol. Un usuario puede estar en varios
/// acueductos con un rol distinto en cada uno. Entidad global.
/// </summary>
public class UsuarioAcueducto : Entidad
{
    public string UsuarioId { get; set; } = string.Empty;
    public int AcueductoId { get; set; }
    public string Rol { get; set; } = Roles.Consulta;
    public bool Activo { get; set; } = true;
    public DateTime CreadoUtc { get; set; } = DateTime.UtcNow;

    public static UsuarioAcueducto Crear(string usuarioId, int acueductoId, string rol)
    {
        if (!Roles.PorAcueducto.Contains(rol))
            throw new ExcepcionDominio($"El rol '{rol}' no existe o no se asigna por acueducto.");
        return new UsuarioAcueducto { UsuarioId = usuarioId, AcueductoId = acueductoId, Rol = rol };
    }
}

/// <summary>Permiso recurso × acción concedido a un rol en un acueducto. Entidad global.</summary>
public class Permiso : Entidad
{
    public int AcueductoId { get; set; }
    public string Rol { get; set; } = string.Empty;

    /// <summary>Nombre del recurso: predios, facturas, recaudo, caja, cartera, pqrs, contabilidad...</summary>
    public string Recurso { get; set; } = string.Empty;
    public string Accion { get; set; } = Acciones.Ver;
}
