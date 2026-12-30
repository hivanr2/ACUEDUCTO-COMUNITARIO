using System.Security.Claims;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido;
using AcueductoComunitario.Infraestructura.Identidad;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AcueductoComunitario.Infraestructura.Aislamiento;

/// <summary>Resultado de resolver el acueducto de una sesión. <see cref="SesionDeOtroAcueducto"/>: el claim de la sesión no coincide con el subdominio.</summary>
public sealed record ResolucionAcueducto(int? AcueductoId, bool EsProveedor, bool SesionDeOtroAcueducto)
{
    public static readonly ResolucionAcueducto Ninguno = new(null, false, false);

    /// <summary>Fija el resultado en el acueducto actual del ámbito que corresponda (petición HTTP o circuito de Blazor).</summary>
    public void AplicarA(IAcueductoActual actual)
    {
        if (AcueductoId is int id) actual.Fijar(id, EsProveedor);
        // El proveedor fuera de un acueducto: solo ve tablas globales hasta que fije uno.
        else if (EsProveedor) actual.Fijar(-1, esProveedor: true);
    }
}

/// <summary>
/// LA regla de qué acueducto es el de una sesión, en un solo sitio. La usan el middleware (peticiones
/// HTTP) y el manejador de circuito de la Web (páginas interactivas de Blazor Server, que corren en un
/// ámbito de servicios distinto del de la petición y por eso no ven lo que el middleware fijó).
///
/// Modo Local: el acueducto de la base (<see cref="AcueductoLocal"/>). Modo Nube: el claim de la sesión
/// manda; sin sesión (portal público), el subdominio.
/// </summary>
public sealed class ResolutorAcueducto(IOptions<OpcionesSistema> opciones, AcueductoLocal local)
{
    private readonly OpcionesSistema _opciones = opciones.Value;

    public async Task<ResolucionAcueducto> ResolverAsync(ClaimsPrincipal usuario, string? host, AcueductoDbContext db, CancellationToken ct = default)
    {
        if (_opciones.Modo == ModoOperacion.Local)
        {
            // Sin acueducto todavía (instalación recién creada) no se fija nada: es lo que deja llegar
            // a la configuración inicial, que es quien lo crea.
            return new ResolucionAcueducto(await local.IdAsync(db, ct), EsProveedor: false, SesionDeOtroAcueducto: false);
        }

        var esProveedor = usuario.HasClaim(Reclamos.EsProveedor, "true");
        int? porSesion = int.TryParse(usuario.FindFirstValue(Reclamos.AcueductoId), out var c) ? c : null;
        int? porSubdominio = await ResolverPorSubdominioAsync(host, db, ct);

        if (porSesion is int s)
            return new ResolucionAcueducto(s, esProveedor, SesionDeOtroAcueducto: porSubdominio is int d && d != s && !esProveedor);
        if (porSubdominio is int sub)
            return new ResolucionAcueducto(sub, esProveedor, false);
        return new ResolucionAcueducto(null, esProveedor, false);
    }

    private async Task<int?> ResolverPorSubdominioAsync(string? host, AcueductoDbContext db, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(_opciones.DominioBase)
            || !host.EndsWith("." + _opciones.DominioBase, StringComparison.OrdinalIgnoreCase))
            return null;

        var codigo = host[..^(_opciones.DominioBase.Length + 1)].ToLowerInvariant();
        if (codigo is "www" or "app" or "admin") return null;

        return await db.AcueductosSet.AsNoTracking()
            .Where(a => a.Codigo == codigo && a.Activo)
            .Select(a => (int?)a.Id)
            .FirstOrDefaultAsync(ct);
    }
}
