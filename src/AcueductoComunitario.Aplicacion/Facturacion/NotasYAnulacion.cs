using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Facturacion;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AcueductoComunitario.Aplicacion.Facturacion;

/// <summary>
/// La única forma de corregir una factura emitida: una nota que mueve el saldo. Valor negativo
/// descuenta (se cobró de más), positivo cobra más. El total emitido no cambia.
/// </summary>
public sealed record EmitirNotaAjuste(int FacturaId, string Motivo, decimal Valor) : IComando<ResultadoDto>;

public sealed class EmitirNotaAjusteValidador : AbstractValidator<EmitirNotaAjuste>
{
    public EmitirNotaAjusteValidador()
    {
        RuleFor(c => c.Motivo).NotEmpty().WithMessage("La nota de ajuste necesita motivo.").MaximumLength(300);
        RuleFor(c => c.Valor).NotEqual(0).WithMessage("La nota de ajuste necesita un valor distinto de cero.");
    }
}

public sealed class EmitirNotaAjusteManejador(
    IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj, IValidator<EmitirNotaAjuste> validador)
    : IManejadorComando<EmitirNotaAjuste, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EmitirNotaAjuste comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId)
            return ResultadoDto.Error("No hay un acueducto en contexto.");

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid)
            return ResultadoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        var factura = await udt.Facturas.FirstOrDefaultAsync(f => f.Id == comando.FacturaId, ct);
        if (factura is null) return ResultadoDto.Error("La factura no existe.");

        try
        {
            var nota = NotaAjuste.Crear(acueductoId, factura.Id, comando.Motivo, comando.Valor, usuario.UsuarioId ?? "sistema", reloj.AhoraUtc);
            factura.AplicarNota(nota);
            udt.Agregar(nota);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(nota.Id);
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoDto.Error(ex.Message);
        }
    }
}

/// <summary>
/// Anula una factura que no tiene pagos aplicados. El motivo queda en el log de la aplicación y el
/// cambio de estado, en la bitácora de auditoría (el interceptor lo escribe solo).
/// </summary>
public sealed record AnularFactura(int FacturaId, string Motivo) : IComando<ResultadoDto>;

public sealed class AnularFacturaManejador(IUnidadDeTrabajo udt, IUsuarioActual usuario, ILogger<AnularFacturaManejador> log)
    : IManejadorComando<AnularFactura, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(AnularFactura comando, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(comando.Motivo))
            return ResultadoDto.Error("Anular una factura necesita motivo.");

        var factura = await udt.Facturas.FirstOrDefaultAsync(f => f.Id == comando.FacturaId, ct);
        if (factura is null) return ResultadoDto.Error("La factura no existe.");

        try
        {
            factura.Anular();
            await udt.GuardarAsync(ct);
            log.LogWarning("Factura {Numero} anulada por {Usuario}: {Motivo}", factura.Numero, usuario.UsuarioId ?? "sistema", comando.Motivo.Trim());
            return ResultadoDto.Ok(factura.Id);
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoDto.Error(ex.Message);
        }
    }
}
