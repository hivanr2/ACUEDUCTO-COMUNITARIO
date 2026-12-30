using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Recaudo;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Recaudo;

// Los tres medios con los que nace el acueducto (Efectivo, Transferencia, QR bancario) los siembra
// SembrarCatalogos; aquí el acueducto agrega los suyos (otra cuenta, otra billetera) y los apaga.

public sealed record ListarMediosPago(bool SoloActivos = true) : IConsulta<IReadOnlyList<MedioPagoDto>>;

public sealed class ListarMediosPagoManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ListarMediosPago, IReadOnlyList<MedioPagoDto>>
{
    public async Task<IReadOnlyList<MedioPagoDto>> ManejarAsync(ListarMediosPago consulta, CancellationToken ct)
    {
        var q = udt.MediosPago.AsQueryable();
        if (consulta.SoloActivos) q = q.Where(m => m.Activo);
        return await q.OrderBy(m => m.Tipo).ThenBy(m => m.Nombre)
            .Select(m => new MedioPagoDto(m.Id, m.Nombre, m.Tipo.ToString(), m.ExigeComprobante, m.CuentaPuc, m.Activo))
            .ToListAsync(ct);
    }
}

public sealed record CrearMedioPago(string Nombre, TipoMedioPago Tipo, bool ExigeComprobante, string? CuentaPuc) : IComando<ResultadoDto>;

public sealed class CrearMedioPagoValidador : AbstractValidator<CrearMedioPago>
{
    public CrearMedioPagoValidador()
    {
        RuleFor(c => c.Nombre).NotEmpty().MaximumLength(60);
        RuleFor(c => c.CuentaPuc).MaximumLength(20);
        RuleFor(c => c.Tipo).IsInEnum();
    }
}

public sealed class CrearMedioPagoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<CrearMedioPago> validador)
    : IManejadorComando<CrearMedioPago, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearMedioPago comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        var nombre = comando.Nombre.Trim();
        if (await udt.MediosPago.AnyAsync(m => m.Nombre == nombre, ct))
            return ResultadoDto.Error($"Ya existe un medio de pago llamado «{nombre}».");

        var medio = new MedioPago
        {
            AcueductoId = acueductoId,
            Nombre = nombre,
            Tipo = comando.Tipo,
            ExigeComprobante = comando.ExigeComprobante,
            CuentaPuc = string.IsNullOrWhiteSpace(comando.CuentaPuc) ? null : comando.CuentaPuc.Trim()
        };
        udt.Agregar(medio);
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(medio.Id);
    }
}

public sealed record EditarMedioPago(int Id, string Nombre, TipoMedioPago Tipo, bool ExigeComprobante, string? CuentaPuc) : IComando<ResultadoDto>;

public sealed class EditarMedioPagoManejador(IUnidadDeTrabajo udt) : IManejadorComando<EditarMedioPago, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EditarMedioPago comando, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(comando.Nombre)) return ResultadoDto.Error("El medio de pago necesita nombre.");
        var medio = await udt.MediosPago.FirstOrDefaultAsync(m => m.Id == comando.Id, ct);
        if (medio is null) return ResultadoDto.Error("El medio de pago no existe.");

        var nombre = comando.Nombre.Trim();
        if (await udt.MediosPago.AnyAsync(m => m.Nombre == nombre && m.Id != comando.Id, ct))
            return ResultadoDto.Error($"Ya existe un medio de pago llamado «{nombre}».");

        medio.Nombre = nombre;
        medio.Tipo = comando.Tipo;
        medio.ExigeComprobante = comando.ExigeComprobante;
        medio.CuentaPuc = string.IsNullOrWhiteSpace(comando.CuentaPuc) ? null : comando.CuentaPuc.Trim();
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(medio.Id);
    }
}

/// <summary>Apaga el medio; los pagos que lo usaron lo conservan. Activo = true lo vuelve a encender.</summary>
public sealed record CambiarEstadoMedioPago(int Id, bool Activo) : IComando<ResultadoDto>;

public sealed class CambiarEstadoMedioPagoManejador(IUnidadDeTrabajo udt) : IManejadorComando<CambiarEstadoMedioPago, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CambiarEstadoMedioPago comando, CancellationToken ct)
    {
        var medio = await udt.MediosPago.FirstOrDefaultAsync(m => m.Id == comando.Id, ct);
        if (medio is null) return ResultadoDto.Error("El medio de pago no existe.");
        if (!comando.Activo && medio.Tipo == TipoMedioPago.Efectivo && !await udt.MediosPago.AnyAsync(m => m.Id != medio.Id && m.Activo && m.Tipo == TipoMedioPago.Efectivo, ct))
            return ResultadoDto.Error("Debe quedar al menos un medio de pago en efectivo activo.");
        medio.Activo = comando.Activo;
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(medio.Id);
    }
}
