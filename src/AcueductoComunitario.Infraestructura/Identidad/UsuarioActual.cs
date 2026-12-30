using System.Security.Claims;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Seguridad;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace AcueductoComunitario.Infraestructura.Identidad;

public static class Reclamos
{
    public const string AcueductoId = "acueducto_id";
    public const string Rol = "acueducto_rol";
    public const string EsProveedor = "es_proveedor";
}

/// <summary>
/// Usuario de la petición HTTP en curso, leído de los claims de la cookie o del JWT.
/// La unidad de trabajo se pide al vuelo y no en el constructor, a propósito: el DbContext construye
/// sus interceptores, el de auditoría pide IUsuarioActual, y si éste pidiera el DbContext al nacer el
/// contenedor entraría en un ciclo sin fin y la aplicación no arrancaría (29/12/2026).
/// </summary>
public sealed class UsuarioActualHttp(IHttpContextAccessor accesor, IAcueductoActual acueducto, IServiceProvider servicios) : IUsuarioActual
{
    private ClaimsPrincipal? Principal => accesor.HttpContext?.User;
    private HashSet<string>? _permisos;

    public string? UsuarioId => Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
    public string? Correo => Principal?.FindFirstValue(ClaimTypes.Email) ?? Principal?.Identity?.Name;
    public string? Rol => Principal?.FindFirstValue(Reclamos.Rol);

    public bool TienePermiso(string recurso, string accion)
    {
        if (Principal?.Identity?.IsAuthenticated != true) return false;
        if (acueducto.EsProveedor || Rol == Roles.Administrador) return true;
        if (acueducto.AcueductoId is not int id || Rol is null) return false;

        _permisos ??= servicios.GetRequiredService<IUnidadDeTrabajo>().Permisos
            .Where(p => p.AcueductoId == id && p.Rol == Rol)
            .Select(p => p.Recurso + ":" + p.Accion)
            .ToHashSet();
        return _permisos.Contains(recurso + ":" + accion);
    }
}

/// <summary>Usuario del sistema para trabajos programados y el instalador.</summary>
public sealed class UsuarioSistema : IUsuarioActual
{
    public string? UsuarioId => "sistema";
    public string? Correo => null;
    public string? Rol => Roles.Administrador;
    public bool TienePermiso(string recurso, string accion) => true;
}
