using Microsoft.Extensions.DependencyInjection;

namespace AcueductoComunitario.Aplicacion.Comun;

/// <summary>
/// Comandos y consultas con handlers propios, sin MediatR (comercial desde julio de 2025).
/// Cada handler se registra por inyección; el mediador solo lo localiza y lo invoca.
/// </summary>
public interface IComando<TRespuesta>;

public interface IConsulta<TRespuesta>;

public interface IManejadorComando<in TComando, TRespuesta> where TComando : IComando<TRespuesta>
{
    Task<TRespuesta> ManejarAsync(TComando comando, CancellationToken ct);
}

public interface IManejadorConsulta<in TConsulta, TRespuesta> where TConsulta : IConsulta<TRespuesta>
{
    Task<TRespuesta> ManejarAsync(TConsulta consulta, CancellationToken ct);
}

public interface IMediador
{
    Task<TRespuesta> EnviarAsync<TRespuesta>(IComando<TRespuesta> comando, CancellationToken ct = default);
    Task<TRespuesta> ConsultarAsync<TRespuesta>(IConsulta<TRespuesta> consulta, CancellationToken ct = default);
}

public sealed class Mediador(IServiceProvider servicios) : IMediador
{
    public Task<TRespuesta> EnviarAsync<TRespuesta>(IComando<TRespuesta> comando, CancellationToken ct = default)
    {
        var tipoManejador = typeof(IManejadorComando<,>).MakeGenericType(comando.GetType(), typeof(TRespuesta));
        dynamic manejador = servicios.GetRequiredService(tipoManejador);
        return manejador.ManejarAsync((dynamic)comando, ct);
    }

    public Task<TRespuesta> ConsultarAsync<TRespuesta>(IConsulta<TRespuesta> consulta, CancellationToken ct = default)
    {
        var tipoManejador = typeof(IManejadorConsulta<,>).MakeGenericType(consulta.GetType(), typeof(TRespuesta));
        dynamic manejador = servicios.GetRequiredService(tipoManejador);
        return manejador.ManejarAsync((dynamic)consulta, ct);
    }
}
