using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.Lecturas;

namespace AcueductoComunitario.Web.Sesion;

/// <summary>
/// Descarga de la plantilla de lecturas. Es un endpoint y no un componente porque un archivo se baja
/// con una navegación del navegador (la cookie de sesión viaja sola), y corre en el ámbito de la
/// petición, donde el middleware ya fijó el acueducto.
/// </summary>
public static class EndpointsLecturas
{
    public static IEndpointRouteBuilder MapLecturas(this IEndpointRouteBuilder app)
    {
        app.MapGet("/lecturas/plantilla/{periodoId:int}", async (int periodoId, int? rutaId, IMediador mediador, CancellationToken ct) =>
        {
            var bytes = await mediador.ConsultarAsync(new GenerarPlantillaLecturas(periodoId, rutaId), ct);
            return Results.File(bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"lecturas-periodo-{periodoId}{(rutaId is int r ? "-ruta-" + r : "")}.xlsx");
        }).RequireAuthorization();
        return app;
    }
}
