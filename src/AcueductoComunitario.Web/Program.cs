using AcueductoComunitario.Aplicacion;
using AcueductoComunitario.Infraestructura;
using AcueductoComunitario.Infraestructura.Identidad;
using AcueductoComunitario.Web.Components;
using AcueductoComunitario.Web.Sesion;
using AcueductoComunitario.Aplicacion.Comun;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Server.Circuits;
using MudBlazor.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration).WriteTo.Console());

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AgregarAplicacion();
builder.Services.AgregarInfraestructura(builder.Configuration);

// Las páginas interactivas corren en un circuito con su propio ámbito: usuario y acueducto se fijan
// ahí al abrirse (CircuitoSesion). La última inscripción de IUsuarioActual es la que resuelve el contenedor.
builder.Services.AddScoped<SesionDelCircuito>();
builder.Services.AddScoped<CircuitHandler, CircuitoSesion>();
builder.Services.AddScoped<IUsuarioActual, UsuarioActualWeb>();

// Oficina: sesión con cookies. El rol por acueducto y el acueducto van como claims
// (Reclamos.AcueductoId, Reclamos.Rol) que se agregan al iniciar sesión.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/ingresar";
        o.AccessDeniedPath = "/sin-permiso";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        o.Cookie.Name = "AcueductoComunitario.Sesion";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
    });
builder.Services.AddAuthorization();

var app = builder.Build();

await AcueductoComunitario.Infraestructura.Persistencia.Migrador.MigrarAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UsarAcueductoActual();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets();

app.MapSesion();
app.MapLecturas();
app.MapFacturas();
app.MapRecaudo();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
