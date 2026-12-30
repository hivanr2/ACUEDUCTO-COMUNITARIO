using System.Security.Claims;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido;
using AcueductoComunitario.Infraestructura.Identidad;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AcueductoComunitario.Infraestructura.Aislamiento;

/// <summary>
/// Primera barrera en HTTP. Modo Local: AcueductoId fijo de appsettings. Modo Nube: el claim
/// de la sesión manda; si no hay sesión (portal público), el subdominio. Un usuario autenticado
/// cuyo claim no coincide con el subdominio recibe 403.
/// </summary>
public sealed class MiddlewareAcueducto(RequestDelegate siguiente, IOptions<OpcionesSistema> opciones)
{
    private readonly OpcionesSistema _opciones = opciones.Value;

    public async Task InvokeAsync(HttpContext http, IAcueductoActual actual, AcueductoDbContext db)
    {
        if (_opciones.Modo == ModoOperacion.Local)
        {
            // Sin acueducto todavía (instalación recién creada) la petición sigue sin fijar: es lo que
            // deja llegar a la configuración inicial, que es quien lo crea.
            if (await http.RequestServices.GetRequiredService<AcueductoLocal>().IdAsync(db, http.RequestAborted) is int local)
                actual.Fijar(local);
            await siguiente(http);
            return;
        }

        var esProveedor = http.User.HasClaim(Reclamos.EsProveedor, "true");
        int? porSesion = int.TryParse(http.User.FindFirstValue(Reclamos.AcueductoId), out var c) ? c : null;
        int? porSubdominio = await ResolverPorSubdominioAsync(http, db);

        if (porSesion is int s)
        {
            if (porSubdominio is int d && d != s && !esProveedor)
            {
                http.Response.StatusCode = StatusCodes.Status403Forbidden;
                await http.Response.WriteAsync("La sesión pertenece a otro acueducto.");
                return;
            }
            actual.Fijar(s, esProveedor);
        }
        else if (porSubdominio is int d)
        {
            actual.Fijar(d, esProveedor);
        }
        else if (esProveedor)
        {
            // El proveedor fuera de un acueducto: solo ve tablas globales hasta que fije uno.
            actual.Fijar(-1, esProveedor: true);
        }

        await siguiente(http);
    }

    private async Task<int?> ResolverPorSubdominioAsync(HttpContext http, AcueductoDbContext db)
    {
        var host = http.Request.Host.Host;
        if (string.IsNullOrEmpty(_opciones.DominioBase) || !host.EndsWith("." + _opciones.DominioBase, StringComparison.OrdinalIgnoreCase))
            return null;

        var codigo = host[..^(_opciones.DominioBase.Length + 1)].ToLowerInvariant();
        if (codigo is "www" or "app" or "admin") return null;

        return await db.AcueductosSet.AsNoTracking()
            .Where(a => a.Codigo == codigo && a.Activo)
            .Select(a => (int?)a.Id)
            .FirstOrDefaultAsync(http.RequestAborted);
    }
}
