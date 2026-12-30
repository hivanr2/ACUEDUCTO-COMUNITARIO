using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.Recaudo;

namespace AcueductoComunitario.Web.Sesion;

/// <summary>
/// El recibo se descarga por una petición HTTP normal (no por el circuito de Blazor): así el navegador
/// lo abre en otra pestaña o lo manda a la impresora. Corre con la sesión de la cookie y el acueducto
/// que fija el middleware.
/// </summary>
public static class EndpointsRecaudo
{
    public static IEndpointRouteBuilder MapRecaudo(this IEndpointRouteBuilder app)
    {
        app.MapGet("/pagos/{id:int}/recibo", async (int id, IMediador mediador, IGeneradorPdfRecibo generador, CancellationToken ct) =>
        {
            var recibo = await mediador.ConsultarAsync(new ObtenerRecibo(id), ct);
            if (recibo is null) return Results.NotFound();
            var pdf = generador.Generar(recibo);
            return Results.File(pdf, "application/pdf", $"recibo-{id}.pdf");
        }).RequireAuthorization();

        return app;
    }
}
