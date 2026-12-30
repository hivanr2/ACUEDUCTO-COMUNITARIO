using AcueductoComunitario.Aplicacion.Acueductos;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Infraestructura.Identidad;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AcueductoComunitario.Web.Sesion;

/// <summary>
/// La cookie de sesión no se puede escribir desde un componente interactivo de Blazor, así que
/// ingresar, elegir acueducto, salir y la configuración inicial son formularios HTML normales
/// (con token antifalsificación) que llegan a estos endpoints mínimos.
/// </summary>
public static class EndpointsSesion
{
    public static IEndpointRouteBuilder MapSesion(this IEndpointRouteBuilder app)
    {
        app.MapPost("/ingresar", IngresarAsync).AllowAnonymous();
        app.MapPost("/elegir-acueducto", ElegirAcueductoAsync).RequireAuthorization();
        // Con (Delegate) a propósito: un método que recibe solo HttpContext y devuelve Task encaja
        // con la sobrecarga de RequestDelegate, que descarta el IResult, y el redirect nunca se escribía.
        app.MapGet("/salir", (Delegate)SalirAsync);
        app.MapPost("/configuracion-inicial", ConfiguracionInicialAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> IngresarAsync(
        HttpContext http, [FromForm] string correo, [FromForm] string contrasena,
        ServicioSesion sesion, IOptions<OpcionesSistema> opciones, CancellationToken ct)
    {
        var validacion = await sesion.ValidarAsync(correo, contrasena);
        if (!validacion.Exito)
            return Results.Redirect($"/ingresar?error={Uri.EscapeDataString(validacion.Error!)}");

        var usuario = validacion.Usuario!;
        int? acueductoId;
        if (opciones.Value.Modo == ModoOperacion.Local)
        {
            acueductoId = await sesion.AcueductoLocalAsync(ct);
        }
        else
        {
            var acueductos = await sesion.AcueductosDeAsync(usuario.Id, ct);
            if (acueductos.Count == 0 && !usuario.EsProveedor)
                return Results.Redirect($"/ingresar?error={Uri.EscapeDataString("El usuario no pertenece a ningún acueducto.")}");
            if (acueductos.Count > 1)
            {
                // Sesión sin acueducto: solo sirve para elegir uno.
                await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, await sesion.ConstruirPrincipalAsync(usuario, null, ct));
                return Results.Redirect("/elegir-acueducto");
            }
            acueductoId = acueductos.Count == 1 ? acueductos[0].Id : null;
        }

        try
        {
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, await sesion.ConstruirPrincipalAsync(usuario, acueductoId, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Results.Redirect($"/ingresar?error={Uri.EscapeDataString(ex.Message)}");
        }
        return Results.Redirect("/");
    }

    private static async Task<IResult> ElegirAcueductoAsync(
        HttpContext http, [FromForm] int acueductoId, ServicioSesion sesion, IUsuarioActual usuarioActual,
        Microsoft.AspNetCore.Identity.UserManager<Usuario> usuarios, CancellationToken ct)
    {
        if (usuarioActual.UsuarioId is not string id) return Results.Redirect("/ingresar");
        var usuario = await usuarios.FindByIdAsync(id);
        if (usuario is null) return Results.Redirect("/salir");

        try
        {
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, await sesion.ConstruirPrincipalAsync(usuario, acueductoId, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Redirect("/sin-permiso");
        }
        return Results.Redirect("/");
    }

    private static async Task<IResult> SalirAsync(HttpContext http)
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.Redirect("/ingresar");
    }

    private static async Task<IResult> ConfiguracionInicialAsync(
        HttpContext http, [FromForm] string nombre, [FromForm] string correo, [FromForm] string contrasena,
        [FromForm] string? nombreAcueducto, [FromForm] string? codigoAcueducto,
        ServicioSesion sesion, IMediador mediador, IOptions<OpcionesSistema> opciones, CancellationToken ct)
    {
        if (await sesion.HayAlgunUsuarioAsync(ct))
            return Results.Redirect("/ingresar");

        // En Local el acueducto ya puede existir (lo creó el instalador); si no, se crea aquí igual que
        // en Nube. Lo que decide es la base, no la configuración.
        int acueductoId;
        var existente = opciones.Value.Modo == ModoOperacion.Local ? await sesion.AcueductoLocalAsync(ct) : null;
        if (existente is int local)
        {
            acueductoId = local;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(nombreAcueducto) || string.IsNullOrWhiteSpace(codigoAcueducto))
                return Results.Redirect($"/configuracion-inicial?error={Uri.EscapeDataString("Indique el nombre y el código del acueducto.")}");
            var creacion = await mediador.EnviarAsync(new CrearAcueducto(nombreAcueducto, codigoAcueducto), ct);
            if (!creacion.Exito || creacion.Id is null)
                return Results.Redirect($"/configuracion-inicial?error={Uri.EscapeDataString(creacion.Mensaje ?? "No se pudo crear el acueducto.")}");
            acueductoId = creacion.Id.Value;
            if (opciones.Value.Modo == ModoOperacion.Local) sesion.FijarAcueductoLocal(acueductoId);
        }

        var resultado = await sesion.CrearPrimerAdministradorAsync(nombre, correo, contrasena, acueductoId, ct);
        if (!resultado.Exito)
            return Results.Redirect($"/configuracion-inicial?error={Uri.EscapeDataString(resultado.Error!)}");

        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, await sesion.ConstruirPrincipalAsync(resultado.Usuario!, acueductoId, ct));
        return Results.Redirect("/");
    }
}
