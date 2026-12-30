using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Suscriptores;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Lecturas;

/// <summary>Los periodos que todavía admiten lecturas (no cerrados), del más reciente al más viejo.</summary>
public sealed record PeriodosParaLectura : IConsulta<IReadOnlyList<PeriodoLecturaDto>>;

public sealed class PeriodosParaLecturaManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<PeriodosParaLectura, IReadOnlyList<PeriodoLecturaDto>>
{
    public async Task<IReadOnlyList<PeriodoLecturaDto>> ManejarAsync(PeriodosParaLectura consulta, CancellationToken ct) =>
        await udt.Periodos.Where(p => p.Estado != EstadoPeriodo.Cerrado)
            .OrderByDescending(p => p.Numero)
            .Select(p => new PeriodoLecturaDto(p.Id, p.Numero, p.Nombre, p.Estado.ToString(), p.Inicio, p.Fin))
            .ToListAsync(ct);
}

public sealed record RutasParaLectura : IConsulta<IReadOnlyList<RutaLecturaDto>>;

public sealed class RutasParaLecturaManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<RutasParaLectura, IReadOnlyList<RutaLecturaDto>>
{
    public async Task<IReadOnlyList<RutaLecturaDto>> ManejarAsync(RutasParaLectura consulta, CancellationToken ct) =>
        await udt.Rutas.Where(r => r.Activa).OrderBy(r => r.Nombre).Select(r => new RutaLecturaDto(r.Id, r.Nombre)).ToListAsync(ct);
}

/// <summary>
/// Una fila por predio del periodo (en orden de ruta), con su lectura si ya la tiene y, si no, la
/// anterior para digitar la nueva. RutaId null trae todas las rutas; los predios sin ruta van al final.
/// </summary>
public sealed record LecturasDelPeriodo(int PeriodoId, int? RutaId = null) : IConsulta<IReadOnlyList<LecturaFilaDto>>;

public sealed class LecturasDelPeriodoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj)
    : IManejadorConsulta<LecturasDelPeriodo, IReadOnlyList<LecturaFilaDto>>
{
    public async Task<IReadOnlyList<LecturaFilaDto>> ManejarAsync(LecturasDelPeriodo consulta, CancellationToken ct)
    {
        var periodo = await udt.Periodos.FirstOrDefaultAsync(p => p.Id == consulta.PeriodoId, ct);
        if (periodo is null) return [];

        var predios = await udt.Predios
            .Where(p => p.Estado != EstadoPredio.Retirado && (consulta.RutaId == null || p.RutaId == consulta.RutaId))
            .ToListAsync(ct);
        if (predios.Count == 0) return [];
        var predioIds = predios.Select(p => p.Id).ToList();

        var suscriptorIds = predios.Select(p => p.SuscriptorId).Distinct().ToList();
        var suscriptores = await udt.Suscriptores.Where(s => suscriptorIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Nombre, ct);

        var tramos = await udt.PrediosMedidores.Where(pm => pm.Hasta == null && predioIds.Contains(pm.PredioId)).ToListAsync(ct);
        var medidorIds = tramos.Select(t => t.MedidorId).Distinct().ToList();
        var seriales = await udt.Medidores.Where(m => medidorIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Serial, ct);
        var tramoPorPredio = tramos.ToDictionary(t => t.PredioId);

        var lecturas = await udt.Lecturas.Where(l => l.PeriodoId == periodo.Id).ToListAsync(ct);
        var lecturaPorTramo = lecturas.ToDictionary(l => l.PredioMedidorId);
        var consumos = await udt.Consumos.Where(c => c.PeriodoId == periodo.Id).ToDictionaryAsync(c => c.LecturaId, ct);
        var categorias = await udt.CategoriasConsumo.ToDictionaryAsync(c => c.Id, ct);

        var sinLectura = tramos.Where(t => !lecturaPorTramo.ContainsKey(t.Id)).ToList();
        var anteriores = await new ServicioLecturas(udt, actual, usuario, reloj).LecturasAnterioresAsync(periodo, sinLectura, ct);

        var filas = new List<LecturaFilaDto>(predios.Count);
        foreach (var predio in predios)
        {
            tramoPorPredio.TryGetValue(predio.Id, out var tramo);
            Lectura? lectura = tramo is not null && lecturaPorTramo.TryGetValue(tramo.Id, out var l) ? l : null;
            Consumo? consumo = lectura is not null && consumos.TryGetValue(lectura.Id, out var c) ? c : null;
            CategoriaConsumo? categoria = consumo?.CategoriaConsumoId is int cid && categorias.TryGetValue(cid, out var cat) ? cat : null;

            decimal? anterior = consumo?.LecturaAnterior
                                ?? (tramo is not null && anteriores.TryGetValue(tramo.Id, out var a) ? a : null);

            filas.Add(new LecturaFilaDto(
                predio.Id, predio.Codigo, predio.Direccion,
                suscriptores.GetValueOrDefault(predio.SuscriptorId, string.Empty),
                predio.RutaId, predio.OrdenEnRuta,
                tramo?.Id, tramo is not null ? seriales.GetValueOrDefault(tramo.MedidorId) : null,
                anterior,
                lectura?.Id, lectura?.Valor, consumo?.M3,
                categoria?.Nombre, categoria?.Color, consumo?.Desperdicio ?? false,
                lectura?.Estado.ToString(), lectura?.Observacion));
        }

        return filas
            .OrderBy(f => f.RutaId is null ? 1 : 0)
            .ThenBy(f => f.RutaId)
            .ThenBy(f => f.OrdenEnRuta)
            .ThenBy(f => f.PredioCodigo)
            .ToList();
    }
}

/// <summary>Cuántos predios van leídos, cuántos faltan, cuántas lecturas están dudosas y cuántos predios no tienen medidor.</summary>
public sealed record ResumenDelPeriodo(int PeriodoId) : IConsulta<ResumenLecturasDto>;

public sealed class ResumenDelPeriodoManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ResumenDelPeriodo, ResumenLecturasDto>
{
    public async Task<ResumenLecturasDto> ManejarAsync(ResumenDelPeriodo consulta, CancellationToken ct)
    {
        var predioIds = await udt.Predios.Where(p => p.Estado != EstadoPredio.Retirado).Select(p => p.Id).ToListAsync(ct);
        var conMedidor = await udt.PrediosMedidores.Where(pm => pm.Hasta == null && predioIds.Contains(pm.PredioId)).Select(pm => pm.Id).ToListAsync(ct);
        var lecturas = await udt.Lecturas.Where(l => l.PeriodoId == consulta.PeriodoId && conMedidor.Contains(l.PredioMedidorId)).ToListAsync(ct);

        var leidos = lecturas.Count;
        var dudosos = lecturas.Count(l => l.Estado == EstadoLectura.Dudosa);
        return new ResumenLecturasDto(
            Predios: predioIds.Count,
            Leidos: leidos,
            Pendientes: conMedidor.Count - leidos,
            Dudosos: dudosos,
            SinMedidor: predioIds.Count - conMedidor.Count);
    }
}
