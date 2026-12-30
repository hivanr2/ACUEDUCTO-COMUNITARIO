using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.AspNetCore.Http;

namespace AcueductoComunitario.Infraestructura.Aislamiento;

/// <summary>
/// Primera barrera en HTTP: fija el acueducto de la petición con la regla de <see cref="ResolutorAcueducto"/>.
/// Un usuario autenticado cuyo claim no coincide con el subdominio recibe 403.
/// </summary>
public sealed class MiddlewareAcueducto(RequestDelegate siguiente)
{
    public async Task InvokeAsync(HttpContext http, IAcueductoActual actual, AcueductoDbContext db, ResolutorAcueducto resolutor)
    {
        var resolucion = await resolutor.ResolverAsync(http.User, http.Request.Host.Host, db, http.RequestAborted);
        if (resolucion.SesionDeOtroAcueducto)
        {
            http.Response.StatusCode = StatusCodes.Status403Forbidden;
            await http.Response.WriteAsync("La sesión pertenece a otro acueducto.");
            return;
        }

        resolucion.AplicarA(actual);
        await siguiente(http);
    }
}
