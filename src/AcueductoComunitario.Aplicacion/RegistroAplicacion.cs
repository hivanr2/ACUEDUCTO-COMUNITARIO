using AcueductoComunitario.Aplicacion.Acueductos;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.ProteccionDatos;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace AcueductoComunitario.Aplicacion;

public static class RegistroAplicacion
{
    /// <summary>Registra el mediador, los validadores y todos los handlers de la capa de aplicación.</summary>
    public static IServiceCollection AgregarAplicacion(this IServiceCollection servicios)
    {
        servicios.AddScoped<IMediador, Mediador>();
        servicios.AddSingleton<IReloj, RelojSistema>();
        servicios.AddValidatorsFromAssemblyContaining<CrearAcueductoValidador>();

        var ensamblado = typeof(RegistroAplicacion).Assembly;
        foreach (var tipo in ensamblado.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            foreach (var interfaz in tipo.GetInterfaces().Where(i => i.IsGenericType))
            {
                var def = interfaz.GetGenericTypeDefinition();
                if (def == typeof(IManejadorComando<,>) || def == typeof(IManejadorConsulta<,>))
                    servicios.AddScoped(interfaz, tipo);
            }
        }

        return servicios;
    }
}
