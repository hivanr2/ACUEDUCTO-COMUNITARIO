using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Comun;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Tarifas;

// Planillas (periodos). La periodicidad la pone el acueducto; el número es consecutivo; dos periodos no
// se solapan y el nuevo arranca el día siguiente al fin del anterior, salvo que el usuario acepte el hueco.

public static class ReglasPeriodo
{
    /// <summary>"AAAA-NN": el año de inicio y el número del periodo dentro del año (bimestre 1 a 6, o mes 1 a 12).</summary>
    public static string NombreSugerido(DateOnly inicio, Periodicidad periodicidad) =>
        periodicidad == Periodicidad.Bimestral
            ? $"{inicio.Year}-{(inicio.Month - 1) / 2 + 1:00}"
            : $"{inicio.Year}-{inicio.Month:00}";

    /// <summary>El periodo que seguiría al último: arranca al día siguiente y cubre los meses de la periodicidad.</summary>
    public static PeriodoSugeridoDto Sugerir(Periodo? ultimo, Periodicidad periodicidad, DateOnly hoy)
    {
        var meses = (int)periodicidad;
        var inicio = ultimo is null ? new DateOnly(hoy.Year, hoy.Month, 1) : ultimo.Fin.AddDays(1);
        var fin = inicio.AddMonths(meses).AddDays(-1);
        var pagoOportuno = fin.AddDays(15);
        var suspension = pagoOportuno.AddDays(15);
        return new PeriodoSugeridoDto((ultimo?.Numero ?? 0) + 1, NombreSugerido(inicio, periodicidad), inicio, fin, pagoOportuno, suspension, periodicidad.ToString());
    }

    public static bool SeSolapan(DateOnly inicioA, DateOnly finA, DateOnly inicioB, DateOnly finB) =>
        inicioA <= finB && finA >= inicioB;

    public static PeriodoDto ADto(Periodo p) => new(
        p.Id, p.Numero, p.Nombre, p.Inicio, p.Fin, p.PagoOportuno, p.Suspension, p.Mantenimiento,
        p.Estado.ToString(), p.Periodicidad.ToString(), p.Meses);
}

public sealed record SugerirPeriodo : IConsulta<PeriodoSugeridoDto>;

public sealed class SugerirPeriodoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IReloj reloj)
    : IManejadorConsulta<SugerirPeriodo, PeriodoSugeridoDto>
{
    public async Task<PeriodoSugeridoDto> ManejarAsync(SugerirPeriodo consulta, CancellationToken ct)
    {
        var periodicidad = await PeriodicidadDelAcueductoAsync(udt, actual, ct);
        var ultimo = await udt.Periodos.OrderByDescending(p => p.Numero).FirstOrDefaultAsync(ct);
        return ReglasPeriodo.Sugerir(ultimo, periodicidad, DateOnly.FromDateTime(reloj.AhoraUtc));
    }

    internal static async Task<Periodicidad> PeriodicidadDelAcueductoAsync(IUnidadDeTrabajo udt, IAcueductoActual actual, CancellationToken ct)
    {
        if (actual.AcueductoId is not int id) return Periodicidad.Bimestral;
        var periodicidad = await udt.Acueductos.Where(a => a.Id == id).Select(a => (Periodicidad?)a.Periodicidad).FirstOrDefaultAsync(ct);
        return periodicidad ?? Periodicidad.Bimestral;
    }
}

/// <summary>Crea el periodo con el número siguiente y la periodicidad del acueducto. AceptarHueco: permite que no empiece justo después del anterior.</summary>
public sealed record CrearPeriodo(
    DateOnly Inicio, DateOnly Fin, DateOnly PagoOportuno, DateOnly Suspension, DateOnly? Mantenimiento = null,
    string? Nombre = null, bool AceptarHueco = false) : IComando<ResultadoDto>;

public sealed class CrearPeriodoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<CrearPeriodo, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearPeriodo comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");

        var periodicidad = await SugerirPeriodoManejador.PeriodicidadDelAcueductoAsync(udt, actual, ct);
        var existentes = await udt.Periodos.OrderByDescending(p => p.Numero).ToListAsync(ct);
        var ultimo = existentes.FirstOrDefault();

        var solapado = existentes.FirstOrDefault(p => ReglasPeriodo.SeSolapan(comando.Inicio, comando.Fin, p.Inicio, p.Fin));
        if (solapado is not null)
            return ResultadoDto.Error($"Las fechas se cruzan con el periodo {solapado.Nombre} ({solapado.Inicio:dd/MM/yyyy} a {solapado.Fin:dd/MM/yyyy}).");
        if (ultimo is not null && comando.Inicio <= ultimo.Fin)
            return ResultadoDto.Error($"El periodo nuevo debe empezar después del {ultimo.Fin:dd/MM/yyyy}, fin del periodo {ultimo.Nombre}.");
        if (ultimo is not null && comando.Inicio != ultimo.Fin.AddDays(1) && !comando.AceptarHueco)
            return ResultadoDto.Error($"Quedan días sin periodo entre el {ultimo.Fin:dd/MM/yyyy} y el {comando.Inicio:dd/MM/yyyy}. Confirme el hueco para continuar.");

        var numero = (ultimo?.Numero ?? 0) + 1;
        var nombre = string.IsNullOrWhiteSpace(comando.Nombre) ? ReglasPeriodo.NombreSugerido(comando.Inicio, periodicidad) : comando.Nombre.Trim();
        if (existentes.Any(p => p.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase)))
            return ResultadoDto.Error($"Ya existe un periodo llamado {nombre}.");

        try
        {
            var periodo = Periodo.Crear(acueductoId, numero, nombre, comando.Inicio, comando.Fin, comando.PagoOportuno, comando.Suspension, periodicidad, comando.Mantenimiento);
            udt.Agregar(periodo);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(periodo.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

/// <summary>Solo en Abierto o EnLecturas; una vez facturado las fechas ya salieron en las facturas.</summary>
public sealed record EditarFechasPeriodo(
    int Id, DateOnly Inicio, DateOnly Fin, DateOnly PagoOportuno, DateOnly Suspension, DateOnly? Mantenimiento) : IComando<ResultadoDto>;

public sealed class EditarFechasPeriodoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<EditarFechasPeriodo, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EditarFechasPeriodo comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var periodo = await udt.Periodos.FirstOrDefaultAsync(p => p.Id == comando.Id, ct);
        if (periodo is null) return ResultadoDto.Error("El periodo no existe.");
        if (periodo.Estado is not (EstadoPeriodo.Abierto or EstadoPeriodo.EnLecturas))
            return ResultadoDto.Error("Las fechas de un periodo facturado o cerrado no se cambian.");

        var otros = await udt.Periodos.Where(p => p.Id != comando.Id).ToListAsync(ct);
        var solapado = otros.FirstOrDefault(p => ReglasPeriodo.SeSolapan(comando.Inicio, comando.Fin, p.Inicio, p.Fin));
        if (solapado is not null)
            return ResultadoDto.Error($"Las fechas se cruzan con el periodo {solapado.Nombre}.");

        try
        {
            // Las mismas reglas de fechas que al crear, sin escribir nada hasta que pasen.
            Periodo.Crear(acueductoId, periodo.Numero, periodo.Nombre, comando.Inicio, comando.Fin, comando.PagoOportuno, comando.Suspension, periodo.Periodicidad, comando.Mantenimiento);
            periodo.Inicio = comando.Inicio;
            periodo.Fin = comando.Fin;
            periodo.PagoOportuno = comando.PagoOportuno;
            periodo.Suspension = comando.Suspension;
            periodo.Mantenimiento = comando.Mantenimiento;
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(periodo.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

public sealed record IniciarLecturasPeriodo(int Id) : IComando<ResultadoDto>;

public sealed class IniciarLecturasPeriodoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<IniciarLecturasPeriodo, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(IniciarLecturasPeriodo comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var periodo = await udt.Periodos.FirstOrDefaultAsync(p => p.Id == comando.Id, ct);
        if (periodo is null) return ResultadoDto.Error("El periodo no existe.");
        try
        {
            periodo.IniciarLecturas();
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(periodo.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

/// <summary>Cierra un periodo ya facturado. Marcarlo facturado lo hace la facturación masiva.</summary>
public sealed record CerrarPeriodo(int Id) : IComando<ResultadoDto>;

public sealed class CerrarPeriodoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<CerrarPeriodo, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CerrarPeriodo comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error("No hay un acueducto en contexto.");
        var periodo = await udt.Periodos.FirstOrDefaultAsync(p => p.Id == comando.Id, ct);
        if (periodo is null) return ResultadoDto.Error("El periodo no existe.");
        try
        {
            periodo.Cerrar();
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(periodo.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

public sealed record ListarPeriodos : IConsulta<IReadOnlyList<PeriodoDto>>;

public sealed class ListarPeriodosManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ListarPeriodos, IReadOnlyList<PeriodoDto>>
{
    public async Task<IReadOnlyList<PeriodoDto>> ManejarAsync(ListarPeriodos consulta, CancellationToken ct) =>
        (await udt.Periodos.OrderByDescending(p => p.Numero).ToListAsync(ct)).Select(ReglasPeriodo.ADto).ToList();
}

public sealed record ObtenerPeriodo(int Id) : IConsulta<PeriodoDto?>;

public sealed class ObtenerPeriodoManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ObtenerPeriodo, PeriodoDto?>
{
    public async Task<PeriodoDto?> ManejarAsync(ObtenerPeriodo consulta, CancellationToken ct)
    {
        var p = await udt.Periodos.FirstOrDefaultAsync(x => x.Id == consulta.Id, ct);
        return p is null ? null : ReglasPeriodo.ADto(p);
    }
}

/// <summary>El último periodo que no está cerrado: el que se está leyendo, facturando o cobrando.</summary>
public sealed record PeriodoActual : IConsulta<PeriodoDto?>;

public sealed class PeriodoActualManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<PeriodoActual, PeriodoDto?>
{
    public async Task<PeriodoDto?> ManejarAsync(PeriodoActual consulta, CancellationToken ct)
    {
        var p = await udt.Periodos.Where(x => x.Estado != EstadoPeriodo.Cerrado).OrderByDescending(x => x.Numero).FirstOrDefaultAsync(ct);
        return p is null ? null : ReglasPeriodo.ADto(p);
    }
}
