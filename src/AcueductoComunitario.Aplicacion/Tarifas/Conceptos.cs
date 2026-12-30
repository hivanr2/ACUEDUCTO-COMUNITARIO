using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Tarifas;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Tarifas;

// Conceptos de facturación. Los del sistema los siembra SembrarCatalogos; aquí se administran los del acueducto.

public sealed record ListarConceptos(bool IncluirInactivos = false) : IConsulta<IReadOnlyList<ConceptoDto>>;

public sealed class ListarConceptosManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ListarConceptos, IReadOnlyList<ConceptoDto>>
{
    public async Task<IReadOnlyList<ConceptoDto>> ManejarAsync(ListarConceptos consulta, CancellationToken ct)
    {
        var query = udt.Conceptos.AsQueryable();
        if (!consulta.IncluirInactivos) query = query.Where(c => c.Activo);
        return (await query.OrderByDescending(c => c.EsDelSistema).ThenBy(c => c.Nombre).ToListAsync(ct))
            .Select(ADto).ToList();
    }

    internal static ConceptoDto ADto(Concepto c) => new(c.Id, c.Codigo, c.Nombre, c.CuentaPuc, c.GeneraInteres, c.EsDelSistema, c.Activo);
}

public sealed record CrearConcepto(string Codigo, string Nombre, string? CuentaPuc, bool GeneraInteres) : IComando<ResultadoDto>;

public sealed class CrearConceptoValidador : AbstractValidator<CrearConcepto>
{
    public CrearConceptoValidador()
    {
        RuleFor(c => c.Codigo).NotEmpty().MaximumLength(40).Matches("^[A-Za-z0-9_-]+$")
            .WithMessage("El código lleva solo letras, dígitos, guion y guion bajo.");
        RuleFor(c => c.Nombre).NotEmpty().MaximumLength(100);
        RuleFor(c => c.CuentaPuc).MaximumLength(20);
    }
}

public sealed class CrearConceptoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<CrearConcepto> validador)
    : IManejadorComando<CrearConcepto, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearConcepto comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        var codigo = comando.Codigo.Trim().ToUpperInvariant();
        if (Concepto.Codigos.DelSistema.Any(s => s.Codigo == codigo))
            return ResultadoDto.Error($"El código {codigo} es de un concepto del sistema.");
        if (await udt.Conceptos.AnyAsync(c => c.Codigo == codigo, ct))
            return ResultadoDto.Error($"Ya existe un concepto con el código {codigo}.");

        var concepto = new Concepto
        {
            AcueductoId = acueductoId,
            Codigo = codigo,
            Nombre = comando.Nombre.Trim(),
            CuentaPuc = string.IsNullOrWhiteSpace(comando.CuentaPuc) ? null : comando.CuentaPuc.Trim(),
            GeneraInteres = comando.GeneraInteres
        };
        udt.Agregar(concepto);
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(concepto.Id);
    }
}

/// <summary>El código no cambia nunca: una factura ya lo lleva escrito.</summary>
public sealed record EditarConcepto(int Id, string Nombre, string? CuentaPuc, bool GeneraInteres) : IComando<ResultadoDto>;

public sealed class EditarConceptoValidador : AbstractValidator<EditarConcepto>
{
    public EditarConceptoValidador()
    {
        RuleFor(c => c.Nombre).NotEmpty().MaximumLength(100);
        RuleFor(c => c.CuentaPuc).MaximumLength(20);
    }
}

public sealed class EditarConceptoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<EditarConcepto> validador)
    : IManejadorComando<EditarConcepto, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EditarConcepto comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        var concepto = await udt.Conceptos.FirstOrDefaultAsync(c => c.Id == comando.Id, ct);
        if (concepto is null) return ResultadoDto.Error("El concepto no existe.");

        concepto.Nombre = comando.Nombre.Trim();
        concepto.CuentaPuc = string.IsNullOrWhiteSpace(comando.CuentaPuc) ? null : comando.CuentaPuc.Trim();
        concepto.GeneraInteres = comando.GeneraInteres;
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(concepto.Id);
    }
}

/// <summary>Baja lógica. Los del sistema no se inactivan: la liquidación los necesita.</summary>
public sealed record CambiarEstadoConcepto(int Id, bool Activo) : IComando<ResultadoDto>;

public sealed class CambiarEstadoConceptoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<CambiarEstadoConcepto, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CambiarEstadoConcepto comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var concepto = await udt.Conceptos.FirstOrDefaultAsync(c => c.Id == comando.Id, ct);
        if (concepto is null) return ResultadoDto.Error("El concepto no existe.");
        if (concepto.EsDelSistema && !comando.Activo)
            return ResultadoDto.Error($"«{concepto.Nombre}» es un concepto del sistema y no se puede inactivar.");

        concepto.Activo = comando.Activo;
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(concepto.Id);
    }
}
