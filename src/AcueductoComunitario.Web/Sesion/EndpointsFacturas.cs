using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.Facturacion;

namespace AcueductoComunitario.Web.Sesion;

/// <summary>
/// Descarga del PDF de la factura. Es una petición HTTP normal (no un componente): el navegador la
/// abre en otra pestaña y la cookie de sesión viaja sola; el middleware fija el acueducto y el filtro
/// global impide ver facturas ajenas.
/// </summary>
public static class EndpointsFacturas
{
    public static IEndpointRouteBuilder MapFacturas(this IEndpointRouteBuilder app)
    {
        app.MapGet("/facturas/{id:int}/pdf", async (int id, IMediador mediador, CancellationToken ct) =>
        {
            var pdf = await mediador.EnviarAsync(new GenerarPdfFactura(id), ct);
            if (!pdf.Exito || pdf.Contenido is null)
                return Results.Problem(pdf.Mensaje ?? "No se pudo generar el PDF.", statusCode: StatusCodes.Status404NotFound);
            return Results.File(pdf.Contenido, "application/pdf", pdf.NombreArchivo);
        }).RequireAuthorization();
        return app;
    }
}
