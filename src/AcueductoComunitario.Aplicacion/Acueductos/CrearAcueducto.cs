using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Comun;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Acueductos;

/// <summary>Crea un acueducto (tenant) con su licencia inicial. Solo el Proveedor en Nube o el instalador en Local.</summary>
public sealed record CrearAcueducto(string Nombre, string Codigo, Periodicidad Periodicidad = Periodicidad.Bimestral, PlanLicencia Plan = PlanLicencia.NubeGratis)
    : IComando<ResultadoDto>;

public sealed class CrearAcueductoValidador : AbstractValidator<CrearAcueducto>
{
    public CrearAcueductoValidador()
    {
        RuleFor(c => c.Nombre).NotEmpty().MaximumLength(150);
        RuleFor(c => c.Codigo).NotEmpty().MaximumLength(40).Matches("^[a-zA-Z0-9-]+$")
            .WithMessage("El código solo admite letras, dígitos y guiones.");
    }
}

public sealed class CrearAcueductoManejador(IUnidadDeTrabajo udt, IReloj reloj, IValidator<CrearAcueducto> validador, IMediador mediador)
    : IManejadorComando<CrearAcueducto, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearAcueducto comando, CancellationToken ct)
    {
        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid)
            return ResultadoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        var codigo = comando.Codigo.Trim().ToLowerInvariant();
        if (await udt.Acueductos.AnyAsync(a => a.Codigo == codigo, ct))
            return ResultadoDto.Error($"Ya existe un acueducto con el código '{codigo}'.");

        try
        {
            var acueducto = Acueducto.Crear(comando.Nombre, codigo, comando.Periodicidad);
            udt.Agregar(acueducto);
            await udt.GuardarAsync(ct);

            var hoy = DateOnly.FromDateTime(reloj.AhoraUtc);
            var licencia = comando.Plan == PlanLicencia.NubeGratis
                ? Licencia.NubeGratisPara(acueducto.Id, hoy)
                : new Licencia { AcueductoId = acueducto.Id, Plan = comando.Plan, VigenteDesde = hoy, VigenteHasta = hoy.AddYears(1) };
            udt.Agregar(licencia);
            await udt.GuardarAsync(ct);

            // Conceptos del sistema, categorías de consumo y medios de pago con los que nace todo acueducto.
            await mediador.EnviarAsync(new SembrarCatalogos(acueducto.Id), ct);

            return ResultadoDto.Ok(acueducto.Id);
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoDto.Error(ex.Message);
        }
    }
}

/// <summary>Acueductos visibles: todos para el Proveedor, el propio para los demás.</summary>
public sealed record ListarAcueductos : IConsulta<IReadOnlyList<AcueductoDto>>;

public sealed class ListarAcueductosManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorConsulta<ListarAcueductos, IReadOnlyList<AcueductoDto>>
{
    public async Task<IReadOnlyList<AcueductoDto>> ManejarAsync(ListarAcueductos consulta, CancellationToken ct)
    {
        var query = udt.Acueductos.Where(a => a.Activo);
        if (!actual.EsProveedor)
            query = query.Where(a => a.Id == actual.AcueductoId);

        return await query.OrderBy(a => a.Nombre)
            .Select(a => new AcueductoDto(a.Id, a.Codigo, a.Nombre, a.Periodicidad.ToString(), a.ZonaHoraria))
            .ToListAsync(ct);
    }
}
