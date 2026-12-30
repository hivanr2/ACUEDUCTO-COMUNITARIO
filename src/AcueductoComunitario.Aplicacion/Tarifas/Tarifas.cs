using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Tarifas;

// ─── Entradas de las tres listas de una tarifa ─────────────────────────────────

public sealed record CargoFijoEntrada(int Estrato, CategoriaUso Categoria, decimal Valor);
public sealed record RangoEntrada(TipoRango Tipo, decimal M3Desde, decimal? M3Hasta, decimal ValorM3);
public sealed record SubsidioEntrada(int Estrato, CategoriaUso Categoria, TipoAjusteTarifa Tipo, decimal Porcentaje);

internal static class TarifasConsultas
{
    /// <summary>La tarifa con sus tres listas; es la forma de cargarla para liquidar o editar.</summary>
    public static IQueryable<Tarifa> Completas(this IQueryable<Tarifa> tarifas) =>
        tarifas.Include(t => t.CargosFijos).Include(t => t.Rangos).Include(t => t.Subsidios);

    /// <summary>
    /// La versión que regía en una fecha, o null. Entra una Vigente o una Cerrada cuyo rango cubra la fecha
    /// (facturar en enero el periodo que terminó en diciembre toma la versión del año anterior, ya cerrada);
    /// un Borrador nunca. La usa también la facturación.
    /// </summary>
    public static Task<Tarifa?> VigenteElAsync(this IQueryable<Tarifa> tarifas, DateOnly fecha, CancellationToken ct) =>
        tarifas.Completas()
            .Where(t => t.Estado != EstadoTarifa.Borrador && t.VigenteDesde <= fecha && (t.VigenteHasta == null || t.VigenteHasta >= fecha))
            .OrderByDescending(t => t.VigenteDesde)
            .FirstOrDefaultAsync(ct);

    public static TarifaDto ADto(this Tarifa t) => new(
        t.Id, t.Nombre, t.VigenteDesde, t.VigenteHasta, t.Estado.ToString(), t.TasaInteresMoraMensual,
        t.CargosFijos.OrderBy(c => c.CategoriaUso).ThenBy(c => c.Estrato).Select(c => new CargoFijoDto(c.Estrato, c.CategoriaUso.ToString(), c.Valor)).ToList(),
        t.Rangos.OrderBy(r => r.M3Desde).Select(r => new RangoTarifaDto(r.Tipo.ToString(), r.M3Desde, r.M3Hasta, r.ValorM3)).ToList(),
        t.Subsidios.OrderBy(s => s.CategoriaUso).ThenBy(s => s.Estrato).Select(s => new SubsidioTarifaDto(s.Estrato, s.CategoriaUso.ToString(), s.Tipo.ToString(), s.Porcentaje)).ToList());

    public static TarifaResumenDto AResumen(this Tarifa t) =>
        new(t.Id, t.Nombre, t.VigenteDesde, t.VigenteHasta, t.Estado.ToString(), t.TasaInteresMoraMensual);
}

// ─── Crear ─────────────────────────────────────────────────────────────────────

/// <summary>Una versión nueva, en Borrador, sin listas todavía.</summary>
public sealed record CrearTarifa(string Nombre, DateOnly VigenteDesde, decimal TasaInteresMoraMensual = 0) : IComando<ResultadoDto>;

public sealed class CrearTarifaValidador : AbstractValidator<CrearTarifa>
{
    public CrearTarifaValidador()
    {
        RuleFor(c => c.Nombre).NotEmpty().MaximumLength(100);
        RuleFor(c => c.TasaInteresMoraMensual).InclusiveBetween(0, 0.10m).WithMessage("La tasa de mora mensual va entre 0 y 10 %.");
    }
}

public sealed class CrearTarifaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<CrearTarifa> validador)
    : IManejadorComando<CrearTarifa, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearTarifa comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        try
        {
            var tarifa = Tarifa.Crear(acueductoId, comando.Nombre, comando.VigenteDesde);
            tarifa.TasaInteresMoraMensual = comando.TasaInteresMoraMensual;
            udt.Agregar(tarifa);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(tarifa.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

// ─── Editar (solo en Borrador) ─────────────────────────────────────────────────

/// <summary>Reemplaza las tres listas y los datos de cabecera. Solo una tarifa en Borrador se edita.</summary>
public sealed record EditarTarifa(
    int Id, string Nombre, DateOnly VigenteDesde, decimal TasaInteresMoraMensual,
    IReadOnlyList<CargoFijoEntrada> CargosFijos, IReadOnlyList<RangoEntrada> Rangos, IReadOnlyList<SubsidioEntrada> Subsidios)
    : IComando<ResultadoDto>;

public sealed class EditarTarifaValidador : AbstractValidator<EditarTarifa>
{
    public EditarTarifaValidador()
    {
        RuleFor(c => c.Nombre).NotEmpty().MaximumLength(100);
        RuleFor(c => c.TasaInteresMoraMensual).InclusiveBetween(0, 0.10m).WithMessage("La tasa de mora mensual va entre 0 y 10 %.");
        RuleForEach(c => c.CargosFijos).ChildRules(r =>
        {
            r.RuleFor(x => x.Estrato).InclusiveBetween(0, 6);
            r.RuleFor(x => x.Valor).GreaterThanOrEqualTo(0).WithMessage("El cargo fijo no puede ser negativo.");
        });
        RuleFor(c => c.CargosFijos)
            .Must(l => l.Select(x => (x.Categoria, x.Estrato)).Distinct().Count() == l.Count)
            .WithMessage("Hay dos cargos fijos para el mismo estrato y categoría.");
        RuleForEach(c => c.Subsidios).ChildRules(r =>
        {
            r.RuleFor(x => x.Estrato).InclusiveBetween(0, 6);
            r.RuleFor(x => x.Porcentaje).InclusiveBetween(0, 1).WithMessage("El porcentaje va entre 0 y 100 %.");
        });
        RuleFor(c => c.Subsidios)
            .Must(l => l.Select(x => (x.Categoria, x.Estrato)).Distinct().Count() == l.Count)
            .WithMessage("Hay dos subsidios o contribuciones para el mismo estrato y categoría.");
    }
}

public sealed class EditarTarifaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<EditarTarifa> validador)
    : IManejadorComando<EditarTarifa, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EditarTarifa comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        var tarifa = await udt.Tarifas.Completas().FirstOrDefaultAsync(t => t.Id == comando.Id, ct);
        if (tarifa is null) return ResultadoDto.Error("La tarifa no existe.");
        if (tarifa.Estado != EstadoTarifa.Borrador)
            return ResultadoDto.Error("Solo se edita una tarifa en borrador: para cambiar valores, copie esta versión y ponga vigente la copia.");

        try
        {
            // Los rangos se validan antes de escribir nada: un hueco deja la lista como estaba.
            var rangosNuevos = comando.Rangos.Select(r => new TarifaRango { AcueductoId = acueductoId, Tipo = r.Tipo, M3Desde = r.M3Desde, M3Hasta = r.M3Hasta, ValorM3 = r.ValorM3 }).ToList();
            if (rangosNuevos.Count > 0) Tarifa.ValidarRangos(rangosNuevos);

            tarifa.Nombre = comando.Nombre.Trim();
            tarifa.VigenteDesde = comando.VigenteDesde;
            tarifa.TasaInteresMoraMensual = comando.TasaInteresMoraMensual;

            foreach (var c in tarifa.CargosFijos.ToList()) udt.Eliminar(c);
            foreach (var r in tarifa.Rangos.ToList()) udt.Eliminar(r);
            foreach (var s in tarifa.Subsidios.ToList()) udt.Eliminar(s);
            tarifa.CargosFijos.Clear();
            tarifa.Rangos.Clear();
            tarifa.Subsidios.Clear();

            tarifa.CargosFijos.AddRange(comando.CargosFijos.Select(c => new TarifaCargoFijo { AcueductoId = acueductoId, Estrato = c.Estrato, CategoriaUso = c.Categoria, Valor = c.Valor }));
            tarifa.Rangos.AddRange(rangosNuevos);
            tarifa.Subsidios.AddRange(comando.Subsidios.Select(s => new TarifaSubsidio { AcueductoId = acueductoId, Estrato = s.Estrato, CategoriaUso = s.Categoria, Tipo = s.Tipo, Porcentaje = s.Porcentaje }));

            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(tarifa.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

// ─── Copiar ────────────────────────────────────────────────────────────────────

/// <summary>Versión nueva en Borrador con las listas de otra: para subir valores sin digitar todo.</summary>
public sealed record CopiarTarifa(int OrigenId, string Nombre, DateOnly VigenteDesde) : IComando<ResultadoDto>;

public sealed class CopiarTarifaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<CopiarTarifa, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CopiarTarifa comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var origen = await udt.Tarifas.Completas().FirstOrDefaultAsync(t => t.Id == comando.OrigenId, ct);
        if (origen is null) return ResultadoDto.Error("La tarifa de origen no existe.");

        try
        {
            var copia = Tarifa.Crear(acueductoId, comando.Nombre, comando.VigenteDesde);
            copia.TasaInteresMoraMensual = origen.TasaInteresMoraMensual;
            copia.CargosFijos.AddRange(origen.CargosFijos.Select(c => new TarifaCargoFijo { AcueductoId = acueductoId, Estrato = c.Estrato, CategoriaUso = c.CategoriaUso, Valor = c.Valor }));
            copia.Rangos.AddRange(origen.Rangos.Select(r => new TarifaRango { AcueductoId = acueductoId, Tipo = r.Tipo, M3Desde = r.M3Desde, M3Hasta = r.M3Hasta, ValorM3 = r.ValorM3 }));
            copia.Subsidios.AddRange(origen.Subsidios.Select(s => new TarifaSubsidio { AcueductoId = acueductoId, Estrato = s.Estrato, CategoriaUso = s.CategoriaUso, Tipo = s.Tipo, Porcentaje = s.Porcentaje }));
            udt.Agregar(copia);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(copia.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

// ─── Poner vigente ─────────────────────────────────────────────────────────────

/// <summary>
/// Pasa la versión a Vigente y cierra la que estaba vigente el día anterior a la entrada de la nueva:
/// una sola vigente por fecha. Una versión que entre antes que la vigente actual no se admite.
/// </summary>
public sealed record PonerTarifaVigente(int Id) : IComando<ResultadoDto>;

public sealed class PonerTarifaVigenteManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<PonerTarifaVigente, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(PonerTarifaVigente comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var tarifa = await udt.Tarifas.Completas().FirstOrDefaultAsync(t => t.Id == comando.Id, ct);
        if (tarifa is null) return ResultadoDto.Error("La tarifa no existe.");
        if (tarifa.Estado == EstadoTarifa.Vigente) return ResultadoDto.Ok(tarifa.Id);

        var vigentes = await udt.Tarifas.Where(t => t.Estado == EstadoTarifa.Vigente && t.Id != tarifa.Id).ToListAsync(ct);
        foreach (var v in vigentes)
        {
            if (v.VigenteDesde >= tarifa.VigenteDesde)
                return ResultadoDto.Error($"La tarifa «{v.Nombre}» ya rige desde {v.VigenteDesde:dd/MM/yyyy}; la nueva debe entrar después.");
        }

        try
        {
            tarifa.PonerVigente();
            foreach (var v in vigentes) v.Cerrar(tarifa.VigenteDesde.AddDays(-1));
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(tarifa.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

// ─── Consultas ─────────────────────────────────────────────────────────────────

public sealed record ListarTarifas : IConsulta<IReadOnlyList<TarifaResumenDto>>;

public sealed class ListarTarifasManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ListarTarifas, IReadOnlyList<TarifaResumenDto>>
{
    public async Task<IReadOnlyList<TarifaResumenDto>> ManejarAsync(ListarTarifas consulta, CancellationToken ct) =>
        (await udt.Tarifas.OrderByDescending(t => t.VigenteDesde).ThenByDescending(t => t.Id).ToListAsync(ct))
        .Select(t => t.AResumen()).ToList();
}

public sealed record ObtenerTarifa(int Id) : IConsulta<TarifaDto?>;

public sealed class ObtenerTarifaManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ObtenerTarifa, TarifaDto?>
{
    public async Task<TarifaDto?> ManejarAsync(ObtenerTarifa consulta, CancellationToken ct) =>
        (await udt.Tarifas.Completas().FirstOrDefaultAsync(t => t.Id == consulta.Id, ct))?.ADto();
}

public sealed record TarifaVigenteEl(DateOnly Fecha) : IConsulta<TarifaDto?>;

public sealed class TarifaVigenteElManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<TarifaVigenteEl, TarifaDto?>
{
    public async Task<TarifaDto?> ManejarAsync(TarifaVigenteEl consulta, CancellationToken ct) =>
        (await udt.Tarifas.VigenteElAsync(consulta.Fecha, ct))?.ADto();
}

/// <summary>"¿Cuánto pagaría?": corre el Liquidador sobre una tarifa sin escribir nada.</summary>
public sealed record SimularLiquidacion(int TarifaId, int Estrato, CategoriaUso Categoria, decimal M3, int Meses)
    : IConsulta<SimulacionLiquidacionDto>;

public sealed class SimularLiquidacionManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<SimularLiquidacion, SimulacionLiquidacionDto>
{
    public async Task<SimulacionLiquidacionDto> ManejarAsync(SimularLiquidacion consulta, CancellationToken ct)
    {
        var tarifa = await udt.Tarifas.Completas().FirstOrDefaultAsync(t => t.Id == consulta.TarifaId, ct);
        if (tarifa is null) return Error("La tarifa no existe.");
        try
        {
            var l = Liquidador.Liquidar(tarifa, consulta.Estrato, consulta.Categoria, consulta.M3, consulta.Meses);
            return new SimulacionLiquidacionDto(
                l.Lineas.Select(x => new LineaLiquidacionDto(x.ConceptoCodigo, x.ConceptoNombre, x.Rango?.ToString(), x.Cantidad, x.ValorUnitario, x.Valor)).ToList(),
                l.CargoFijo, l.Consumo, l.Subtotal, l.Subsidio, l.ValorServicio);
        }
        catch (ExcepcionDominio ex) { return Error(ex.Message); }
    }

    private static SimulacionLiquidacionDto Error(string mensaje) => new([], 0, 0, 0, 0, 0, mensaje);
}
