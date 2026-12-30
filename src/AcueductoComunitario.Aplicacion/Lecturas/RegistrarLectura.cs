using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Comun;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Lecturas;

/// <summary>
/// Registra la lectura de un predio-medidor en un periodo. Idempotente por clave; si el predio ya tiene
/// lectura en el periodo, la corrige. Calcula y guarda el consumo con su categoría.
/// </summary>
public sealed record RegistrarLectura(
    int PeriodoId,
    int PredioMedidorId,
    decimal Valor,
    DateTime? FechaUtc,
    OrigenLectura Origen,
    Guid ClaveIdempotencia,
    string? Observacion = null) : IComando<ResultadoLecturaDto>;

public sealed class RegistrarLecturaValidador : AbstractValidator<RegistrarLectura>
{
    public RegistrarLecturaValidador()
    {
        RuleFor(c => c.PeriodoId).GreaterThan(0);
        RuleFor(c => c.PredioMedidorId).GreaterThan(0);
        RuleFor(c => c.Valor).GreaterThanOrEqualTo(0).WithMessage("La lectura no puede ser negativa.");
        RuleFor(c => c.ClaveIdempotencia).NotEqual(Guid.Empty).WithMessage("La lectura necesita clave de idempotencia.");
        RuleFor(c => c.Observacion).MaximumLength(500);
    }
}

public sealed class RegistrarLecturaManejador(
    IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj, IValidator<RegistrarLectura> validador)
    : IManejadorComando<RegistrarLectura, ResultadoLecturaDto>
{
    public async Task<ResultadoLecturaDto> ManejarAsync(RegistrarLectura comando, CancellationToken ct)
    {
        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid)
            return ResultadoLecturaDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        try
        {
            return await new ServicioLecturas(udt, actual, usuario, reloj).RegistrarAsync(
                comando.PeriodoId, comando.PredioMedidorId, comando.Valor, comando.FechaUtc, comando.Origen,
                comando.ClaveIdempotencia, comando.Observacion, ct);
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoLecturaDto.Error(ex.Message);
        }
    }
}

/// <summary>Corrige una lectura ya registrada; conserva el valor original y quién la cambió.</summary>
public sealed record CorregirLectura(int LecturaId, decimal NuevoValor, string? Observacion = null) : IComando<ResultadoLecturaDto>;

public sealed class CorregirLecturaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj)
    : IManejadorComando<CorregirLectura, ResultadoLecturaDto>
{
    public async Task<ResultadoLecturaDto> ManejarAsync(CorregirLectura comando, CancellationToken ct)
    {
        var lectura = await udt.Lecturas.FirstOrDefaultAsync(l => l.Id == comando.LecturaId, ct);
        if (lectura is null) return ResultadoLecturaDto.Error("La lectura no existe.");

        try
        {
            // Registrar con el mismo periodo y tramo ES la corrección (una lectura por predio y periodo).
            return await new ServicioLecturas(udt, actual, usuario, reloj).RegistrarAsync(
                lectura.PeriodoId, lectura.PredioMedidorId, comando.NuevoValor, null, lectura.Origen,
                Guid.NewGuid(), comando.Observacion, ct);
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoLecturaDto.Error(ex.Message);
        }
    }
}

/// <summary>Da por buena una lectura dudosa después de revisarla en oficina.</summary>
public sealed record ConfirmarLectura(int LecturaId) : IComando<ResultadoDto>;

public sealed class ConfirmarLecturaManejador(IUnidadDeTrabajo udt) : IManejadorComando<ConfirmarLectura, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(ConfirmarLectura comando, CancellationToken ct)
    {
        var lectura = await udt.Lecturas.FirstOrDefaultAsync(l => l.Id == comando.LecturaId, ct);
        if (lectura is null) return ResultadoDto.Error("La lectura no existe.");

        var periodo = await udt.Periodos.FirstOrDefaultAsync(p => p.Id == lectura.PeriodoId, ct);
        if (periodo is null || periodo.Estado is not (EstadoPeriodo.Abierto or EstadoPeriodo.EnLecturas))
            return ResultadoDto.Error("El periodo ya no admite cambios en sus lecturas.");

        lectura.Confirmar();
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(lectura.Id);
    }
}
