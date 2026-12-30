using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Archivos;
using AcueductoComunitario.Infraestructura.Auditoria;
using AcueductoComunitario.Infraestructura.Identidad;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AcueductoComunitario.Infraestructura;

public static class RegistroInfraestructura
{
    /// <summary>
    /// Registra persistencia, aislamiento, auditoría, Identity y almacenamiento.
    /// <paramref name="esProcesoSinHttp"/> = true para Trabajos y el instalador (usuario Sistema).
    /// </summary>
    public static IServiceCollection AgregarInfraestructura(
        this IServiceCollection servicios, IConfiguration configuracion, bool esProcesoSinHttp = false)
    {
        servicios.Configure<OpcionesSistema>(configuracion.GetSection(OpcionesSistema.Seccion));

        servicios.AddScoped<IAcueductoActual, AcueductoActual>();
        if (esProcesoSinHttp)
        {
            servicios.AddScoped<IUsuarioActual, UsuarioSistema>();
        }
        else
        {
            servicios.AddHttpContextAccessor();
            servicios.AddScoped<IUsuarioActual, UsuarioActualHttp>();
            servicios.AddScoped<ServicioSesion>();
        }

        servicios.AddScoped<InterceptorAislamientoEscritura>();
        servicios.AddScoped<InterceptorSesionSql>();
        servicios.AddScoped<InterceptorAuditoria>();

        servicios.AddDbContext<AcueductoDbContext>((sp, opciones) =>
        {
            // Reintentos cortos a propósito: con los seis por omisión (hasta 30 s cada uno) una instancia
            // mal escrita dejaba la consola en blanco más de un minuto antes de decir que no conectaba.
            opciones.UseSqlServer(configuracion.GetConnectionString("Acueducto"),
                sql => sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null));
            opciones.AddInterceptors(
                sp.GetRequiredService<InterceptorSesionSql>(),
                sp.GetRequiredService<InterceptorAislamientoEscritura>(),
                sp.GetRequiredService<InterceptorAuditoria>());
        });
        servicios.AddScoped<IUnidadDeTrabajo>(sp => sp.GetRequiredService<AcueductoDbContext>());

        servicios.AddSingleton<IAlmacenamiento, AlmacenamientoDisco>();

        servicios.Configure<OpcionesJwt>(configuracion.GetSection(OpcionesJwt.Seccion));
        servicios.AddScoped<EmisorJwt>();

        servicios.AddIdentityCore<Usuario>(o =>
            {
                o.Password.RequiredLength = 10;
                o.User.RequireUniqueEmail = true;
                o.SignIn.RequireConfirmedEmail = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AcueductoDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        return servicios;
    }

    /// <summary>Primera barrera en HTTP: resuelve el acueducto antes de cualquier consulta.</summary>
    public static IApplicationBuilder UsarAcueductoActual(this IApplicationBuilder app) =>
        app.UseMiddleware<MiddlewareAcueducto>();
}
