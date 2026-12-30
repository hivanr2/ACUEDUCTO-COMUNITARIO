using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Suscriptores;

// ─── Crear / editar ────────────────────────────────────────────────────────────

public sealed record CrearMedidor(string Serial, string? Marca, string? Diametro, DateOnly? FechaInstalacion, decimal LecturaInicial)
    : IComando<ResultadoDto>;

public sealed class CrearMedidorValidador : AbstractValidator<CrearMedidor>
{
    public CrearMedidorValidador()
    {
        RuleFor(c => c.Serial).NotEmpty().WithMessage("El serial es obligatorio.").MaximumLength(50);
        RuleFor(c => c.Marca).MaximumLength(60);
        RuleFor(c => c.Diametro).MaximumLength(20);
        RuleFor(c => c.LecturaInicial).GreaterThanOrEqualTo(0).WithMessage("La lectura inicial no puede ser negativa.");
    }
}

public sealed class CrearMedidorManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<CrearMedidor> validador)
    : IManejadorComando<CrearMedidor, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearMedidor comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var serial = comando.Serial.Trim().ToUpperInvariant();
        if (await udt.Medidores.AnyAsync(m => m.Serial == serial, ct))
            return ResultadoDto.Error($"Ya existe un medidor con el serial {serial}.");

        try
        {
            var medidor = Medidor.Crear(acueductoId, serial, comando.LecturaInicial, comando.Marca, comando.Diametro, comando.FechaInstalacion);
            udt.Agregar(medidor);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(medidor.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
        catch (DbUpdateException) { return ResultadoDto.Error($"Ya existe un medidor con el serial {serial}."); }
    }
}

public sealed record EditarMedidor(int Id, string Serial, string? Marca, string? Diametro, DateOnly? FechaInstalacion, decimal LecturaInicial, bool Activo)
    : IComando<ResultadoDto>;

public sealed class EditarMedidorValidador : AbstractValidator<EditarMedidor>
{
    public EditarMedidorValidador()
    {
        RuleFor(c => c.Id).GreaterThan(0);
        RuleFor(c => c.Serial).NotEmpty().WithMessage("El serial es obligatorio.").MaximumLength(50);
        RuleFor(c => c.Marca).MaximumLength(60);
        RuleFor(c => c.Diametro).MaximumLength(20);
        RuleFor(c => c.LecturaInicial).GreaterThanOrEqualTo(0).WithMessage("La lectura inicial no puede ser negativa.");
    }
}

public sealed class EditarMedidorManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<EditarMedidor> validador)
    : IManejadorComando<EditarMedidor, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EditarMedidor comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var medidor = await udt.Medidores.FirstOrDefaultAsync(m => m.Id == comando.Id, ct);
        if (medidor is null) return ResultadoDto.Error("El medidor no existe.");

        var serial = comando.Serial.Trim().ToUpperInvariant();
        if (await udt.Medidores.AnyAsync(m => m.Serial == serial && m.Id != comando.Id, ct))
            return ResultadoDto.Error($"Ya existe otro medidor con el serial {serial}.");
        if (!comando.Activo && await udt.PrediosMedidores.AnyAsync(pm => pm.MedidorId == comando.Id && pm.Hasta == null, ct))
            return ResultadoDto.Error("El medidor está instalado en un predio; retírelo antes de inactivarlo.");

        medidor.Serial = serial;
        medidor.Marca = string.IsNullOrWhiteSpace(comando.Marca) ? null : comando.Marca.Trim();
        medidor.Diametro = string.IsNullOrWhiteSpace(comando.Diametro) ? null : comando.Diametro.Trim();
        medidor.FechaInstalacion = comando.FechaInstalacion;
        medidor.LecturaInicial = comando.LecturaInicial;
        medidor.Activo = comando.Activo;

        try
        {
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(medidor.Id);
        }
        catch (DbUpdateException) { return ResultadoDto.Error($"Ya existe otro medidor con el serial {serial}."); }
    }
}

// ─── Instalar / retirar ────────────────────────────────────────────────────────

/// <summary>
/// Instala un medidor en un predio. Si el predio tiene otro instalado, lo retira primero con la lectura
/// final y el acta (obligatoria la lectura final en ese caso). Un medidor no puede estar activo en dos predios.
/// </summary>
public sealed record InstalarMedidorEnPredio(int PredioId, int MedidorId, DateOnly Desde, decimal? LecturaFinalDelAnterior, string? Acta)
    : IComando<ResultadoDto>;

public sealed class InstalarMedidorEnPredioManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<InstalarMedidorEnPredio, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(InstalarMedidorEnPredio comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error(Textos.SinAcueducto);

        var predio = await udt.Predios.FirstOrDefaultAsync(p => p.Id == comando.PredioId, ct);
        if (predio is null) return ResultadoDto.Error("El predio no existe.");
        if (predio.Estado == EstadoPredio.Retirado) return ResultadoDto.Error("A un predio retirado no se le instala medidor.");

        var medidor = await udt.Medidores.FirstOrDefaultAsync(m => m.Id == comando.MedidorId, ct);
        if (medidor is null) return ResultadoDto.Error("El medidor no existe.");
        if (!medidor.Activo) return ResultadoDto.Error($"El medidor {medidor.Serial} está inactivo.");

        var instaladoEnOtro = await (from pm in udt.PrediosMedidores
                                     join p in udt.Predios on pm.PredioId equals p.Id
                                     where pm.MedidorId == comando.MedidorId && pm.Hasta == null
                                     select p.Codigo).FirstOrDefaultAsync(ct);
        if (instaladoEnOtro is not null)
            return ResultadoDto.Error(instaladoEnOtro == predio.Codigo
                ? $"El medidor {medidor.Serial} ya está instalado en este predio."
                : $"El medidor {medidor.Serial} está instalado en el predio {instaladoEnOtro}; retírelo de allá primero.");

        var activo = await udt.PrediosMedidores.FirstOrDefaultAsync(pm => pm.PredioId == comando.PredioId && pm.Hasta == null, ct);
        try
        {
            if (activo is not null)
            {
                if (comando.LecturaFinalDelAnterior is not decimal lecturaFinal)
                    return ResultadoDto.Error("El predio ya tiene un medidor: indique la lectura final del que sale.");
                activo.Retirar(comando.Desde, lecturaFinal, comando.Acta);
            }

            var tramo = PredioMedidor.Instalar(acueductoId, comando.PredioId, comando.MedidorId, comando.Desde);
            tramo.Acta = string.IsNullOrWhiteSpace(comando.Acta) ? null : comando.Acta.Trim();
            medidor.FechaInstalacion ??= comando.Desde;
            udt.Agregar(tramo);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(tramo.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
        catch (DbUpdateException) { return ResultadoDto.Error("El predio ya tiene un medidor activo o el medidor ya está instalado en otro predio."); }
    }
}

/// <summary>Cierra el tramo activo del predio con la lectura final y el acta; el predio queda sin medidor.</summary>
public sealed record RetirarMedidorDePredio(int PredioId, DateOnly Hasta, decimal LecturaFinal, string? Acta) : IComando<ResultadoDto>;

public sealed class RetirarMedidorDePredioManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<RetirarMedidorDePredio, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(RetirarMedidorDePredio comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);

        var activo = await udt.PrediosMedidores.FirstOrDefaultAsync(pm => pm.PredioId == comando.PredioId && pm.Hasta == null, ct);
        if (activo is null) return ResultadoDto.Error("El predio no tiene medidor instalado.");

        try
        {
            activo.Retirar(comando.Hasta, comando.LecturaFinal, comando.Acta);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(activo.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

// ─── Consultas ─────────────────────────────────────────────────────────────────

/// <summary>Búsqueda por serial o marca; con SoloLibres, solo los que no están instalados en ningún predio.</summary>
public sealed record BuscarMedidores(string? Texto = null, bool SoloActivos = true, bool SoloLibres = false, int Pagina = 1, int Tamano = 25)
    : IConsulta<PaginaDto<MedidorDto>>;

public sealed class BuscarMedidoresManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<BuscarMedidores, PaginaDto<MedidorDto>>
{
    public async Task<PaginaDto<MedidorDto>> ManejarAsync(BuscarMedidores consulta, CancellationToken ct)
    {
        var pagina = Math.Max(1, consulta.Pagina);
        var tamano = Math.Clamp(consulta.Tamano, 1, 200);

        var query = udt.Medidores.AsQueryable();
        if (consulta.SoloActivos) query = query.Where(m => m.Activo);
        if (consulta.SoloLibres) query = query.Where(m => !udt.PrediosMedidores.Any(pm => pm.MedidorId == m.Id && pm.Hasta == null));
        if (!string.IsNullOrWhiteSpace(consulta.Texto))
        {
            var texto = consulta.Texto.Trim();
            query = query.Where(m => m.Serial.Contains(texto) || (m.Marca != null && m.Marca.Contains(texto)));
        }

        var total = await query.CountAsync(ct);
        var elementos = await query
            .OrderBy(m => m.Serial)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .Select(m => new MedidorDto(
                m.Id, m.Serial, m.Marca, m.Diametro, m.FechaInstalacion, m.LecturaInicial, m.Activo,
                udt.PrediosMedidores.Where(pm => pm.MedidorId == m.Id && pm.Hasta == null).Select(pm => (int?)pm.PredioId).FirstOrDefault(),
                (from pm in udt.PrediosMedidores
                 join p in udt.Predios on pm.PredioId equals p.Id
                 where pm.MedidorId == m.Id && pm.Hasta == null
                 select p.Codigo).FirstOrDefault()))
            .ToListAsync(ct);

        return new PaginaDto<MedidorDto>(elementos, total, pagina, tamano);
    }
}

/// <summary>Todos los tramos del predio, del más reciente al más antiguo; el activo va primero.</summary>
public sealed record HistorialMedidoresDelPredio(int PredioId) : IConsulta<IReadOnlyList<PredioMedidorDto>>;

public sealed class HistorialMedidoresDelPredioManejador(IUnidadDeTrabajo udt)
    : IManejadorConsulta<HistorialMedidoresDelPredio, IReadOnlyList<PredioMedidorDto>>
{
    public async Task<IReadOnlyList<PredioMedidorDto>> ManejarAsync(HistorialMedidoresDelPredio consulta, CancellationToken ct)
    {
        var codigo = await udt.Predios.Where(p => p.Id == consulta.PredioId).Select(p => p.Codigo).FirstOrDefaultAsync(ct);
        return codigo is null ? [] : await HistorialAsync(udt, consulta.PredioId, codigo, ct);
    }

    internal static async Task<IReadOnlyList<PredioMedidorDto>> HistorialAsync(IUnidadDeTrabajo udt, int predioId, string codigo, CancellationToken ct) =>
        await (from pm in udt.PrediosMedidores
               join m in udt.Medidores on pm.MedidorId equals m.Id
               where pm.PredioId == predioId
               orderby pm.Hasta == null descending, pm.Desde descending
               select new PredioMedidorDto(pm.Id, pm.PredioId, codigo, m.Id, m.Serial, m.Marca, pm.Desde, pm.Hasta, pm.LecturaFinal, pm.Acta, pm.Hasta == null))
            .ToListAsync(ct);
}
