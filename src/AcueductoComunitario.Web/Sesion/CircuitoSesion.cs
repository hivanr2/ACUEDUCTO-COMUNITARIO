using System.Security.Claims;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Seguridad;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Identidad;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace AcueductoComunitario.Web.Sesion;

/// <summary>
/// Las páginas interactivas de Blazor Server corren en un CIRCUITO con su propio ámbito de servicios,
/// distinto del de la petición HTTP: lo que el middleware fija en la petición (acueducto actual) y lo
/// que IHttpContextAccessor sabe (usuario) no llegan a los componentes. El 30/12/2026 la pantalla de
/// inicio decía «No hay acueducto en contexto» con la sesión recién abierta por eso.
///
/// Este manejador corre al abrirse cada circuito, en SU ámbito, y deja fijados el usuario y el
/// acueducto con la misma regla que usa el middleware (<see cref="ResolutorAcueducto"/>).
/// </summary>
public sealed class CircuitoSesion(
    AuthenticationStateProvider autenticacion,
    IAcueductoActual acueducto,
    SesionDelCircuito sesion,
    ResolutorAcueducto resolutor,
    AcueductoDbContext db,
    IHttpContextAccessor accesor,
    ILogger<CircuitoSesion> log) : CircuitHandler
{
    public override async Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken ct)
    {
        var estado = await autenticacion.GetAuthenticationStateAsync();
        sesion.Usuario = estado.User;

        // El host solo hace falta para el portal público por subdominio (Nube). Al abrirse el circuito
        // la petición del WebSocket todavía está a mano; si no, se resuelve sin subdominio.
        var host = accesor.HttpContext?.Request.Host.Host;
        var resolucion = await resolutor.ResolverAsync(estado.User, host, db, ct);
        if (resolucion.SesionDeOtroAcueducto)
        {
            log.LogWarning("Circuito {Circuito}: la sesión pertenece a otro acueducto; no se fija ninguno", circuit.Id);
            return;
        }

        resolucion.AplicarA(acueducto);
    }
}

/// <summary>El usuario del circuito, puesto por <see cref="CircuitoSesion"/> al abrirse.</summary>
public sealed class SesionDelCircuito
{
    public ClaimsPrincipal? Usuario { get; set; }
}

/// <summary>
/// IUsuarioActual de la Web: en una página interactiva lee el usuario del circuito; en una petición
/// normal (formularios de sesión, páginas estáticas), el de HttpContext. Sustituye en la Web a
/// UsuarioActualHttp, que solo conoce HttpContext.
/// </summary>
public sealed class UsuarioActualWeb(
    SesionDelCircuito sesion,
    IHttpContextAccessor accesor,
    IAcueductoActual acueducto,
    IServiceProvider servicios) : IUsuarioActual
{
    private ClaimsPrincipal? Principal => sesion.Usuario ?? accesor.HttpContext?.User;
    private HashSet<string>? _permisos;

    public string? UsuarioId => Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
    public string? Correo => Principal?.FindFirstValue(ClaimTypes.Email) ?? Principal?.Identity?.Name;
    public string? Rol => Principal?.FindFirstValue(Reclamos.Rol);

    public bool TienePermiso(string recurso, string accion)
    {
        if (Principal?.Identity?.IsAuthenticated != true) return false;
        if (acueducto.EsProveedor || Rol == Roles.Administrador) return true;
        if (acueducto.AcueductoId is not int id || Rol is null) return false;

        // Al vuelo y no en el constructor: el DbContext construye sus interceptores y uno de ellos pide
        // IUsuarioActual; pedir aquí el DbContext al nacer sería el ciclo del 29/12/2026 otra vez.
        _permisos ??= servicios.GetRequiredService<IUnidadDeTrabajo>().Permisos
            .Where(p => p.AcueductoId == id && p.Rol == Rol)
            .Select(p => p.Recurso + ":" + p.Accion)
            .ToHashSet();
        return _permisos.Contains(recurso + ":" + accion);
    }
}
