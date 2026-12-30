using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Lecturas;

/// <summary>
/// El núcleo de registrar una lectura, compartido por la captura web, la corrección y la importación
/// desde Excel: una sola regla para la lectura anterior, el consumo, la categoría y lo dudoso.
///
/// Lectura anterior: la del periodo anterior más reciente del MISMO predio-medidor; sin ninguna, la
/// lectura inicial del aparato (un medidor nuevo arranca con la suya, no con la final del retirado).
/// Dudosa: el consumo supera el doble del promedio de los últimos tres periodos del predio, o, sin
/// historia, pasa de 50 m³. Una lectura menor que la anterior no se guarda: se rechaza con el motivo.
/// </summary>
public sealed class ServicioLecturas(IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj)
{
    public const decimal TopeSinHistoria = 50m;

    public async Task<ResultadoLecturaDto> RegistrarAsync(
        int periodoId, int predioMedidorId, decimal valor, DateTime? fechaUtc, OrigenLectura origen,
        Guid claveIdempotencia, string? observacion, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId)
            return ResultadoLecturaDto.Error("No hay un acueducto en contexto.");
        if (claveIdempotencia == Guid.Empty)
            return ResultadoLecturaDto.Error("La lectura necesita clave de idempotencia.");
        if (valor < 0)
            return ResultadoLecturaDto.Error("La lectura no puede ser negativa.");

        // Idempotencia: la misma clave se acepta una sola vez; un reenvío devuelve lo que ya quedó.
        var repetida = await udt.Lecturas.FirstOrDefaultAsync(l => l.ClaveIdempotencia == claveIdempotencia, ct);
        if (repetida is not null)
            return await ResultadoDeAsync(repetida, corregida: false, ct);

        var periodo = await udt.Periodos.FirstOrDefaultAsync(p => p.Id == periodoId, ct);
        if (periodo is null) return ResultadoLecturaDto.Error("El periodo no existe.");
        if (periodo.Estado is not (EstadoPeriodo.Abierto or EstadoPeriodo.EnLecturas))
            return ResultadoLecturaDto.Error($"El periodo {periodo.Nombre} ya está {periodo.Estado.ToString().ToLowerInvariant()}: no admite lecturas.");

        var tramo = await udt.PrediosMedidores.FirstOrDefaultAsync(pm => pm.Id == predioMedidorId, ct);
        if (tramo is null) return ResultadoLecturaDto.Error("El predio no tiene ese medidor.");
        if (!tramo.Activo) return ResultadoLecturaDto.Error("Ese medidor ya fue retirado del predio.");

        var lecturaAnterior = await LecturaAnteriorAsync(periodo, tramo, ct);
        if (valor < lecturaAnterior)
            return ResultadoLecturaDto.Error(
                $"La lectura {valor:0.###} es menor que la anterior {lecturaAnterior:0.###}: revise el medidor o registre un cambio de aparato.");

        var existente = await udt.Lecturas.FirstOrDefaultAsync(l => l.PeriodoId == periodoId && l.PredioMedidorId == predioMedidorId, ct);
        var ahora = reloj.AhoraUtc;

        if (existente is not null)
        {
            // Segunda lectura del mismo predio en el periodo: es una corrección, y conserva el valor original.
            try { existente.Corregir(valor, usuario.UsuarioId ?? "sistema", ahora, observacion); }
            catch (ExcepcionDominio ex) { return ResultadoLecturaDto.Error(ex.Message); }

            var consumoExistente = await udt.Consumos.FirstOrDefaultAsync(c => c.LecturaId == existente.Id, ct)
                                   ?? Consumo.Calcular(acueductoId, existente, tramo.PredioId, lecturaAnterior);
            if (consumoExistente.Id == 0) udt.Agregar(consumoExistente);
            await RecalcularConsumoAsync(consumoExistente, existente, tramo.PredioId, lecturaAnterior, periodo, ct);
            await udt.GuardarAsync(ct);
            return await ResultadoDeAsync(existente, corregida: true, ct);
        }

        var lectura = Lectura.Registrar(acueductoId, periodoId, predioMedidorId, valor, fechaUtc ?? ahora, origen, claveIdempotencia, usuario.UsuarioId);
        lectura.Observacion = string.IsNullOrWhiteSpace(observacion) ? null : observacion.Trim();

        await udt.EjecutarEnTransaccionAsync(async c =>
        {
            if (periodo.Estado == EstadoPeriodo.Abierto) periodo.IniciarLecturas();
            udt.Agregar(lectura);
            await udt.GuardarAsync(c); // el consumo necesita el Id de la lectura

            var consumo = Consumo.Calcular(acueductoId, lectura, tramo.PredioId, lecturaAnterior);
            udt.Agregar(consumo);
            await RecalcularConsumoAsync(consumo, lectura, tramo.PredioId, lecturaAnterior, periodo, c);
            await udt.GuardarAsync(c);
        }, ct);

        return await ResultadoDeAsync(lectura, corregida: false, ct);
    }

    /// <summary>Categoría, desperdicio, promedio y marca de dudosa de un consumo ya calculado.</summary>
    private async Task RecalcularConsumoAsync(Consumo consumo, Lectura lectura, int predioId, decimal lecturaAnterior, Periodo periodo, CancellationToken ct)
    {
        consumo.LecturaAnterior = lecturaAnterior;
        consumo.LecturaActual = lectura.Valor;
        consumo.M3 = lectura.Valor - lecturaAnterior;

        var categorias = await udt.CategoriasConsumo.OrderBy(c => c.Orden).ToListAsync(ct);
        var categoria = Clasificar(categorias, consumo.M3);
        consumo.CategoriaConsumoId = categoria?.Id;
        consumo.Desperdicio = categoria is not null && categoria.M3Hasta is null && categorias.Count > 1;

        consumo.PromedioAnterior = await PromedioAnteriorAsync(predioId, periodo, ct);
        var motivo = MotivoDudosa(consumo.M3, consumo.PromedioAnterior);
        if (motivo is not null) lectura.MarcarDudosa(motivo);
        else if (lectura.Estado == EstadoLectura.Dudosa) lectura.Estado = EstadoLectura.Corregida;
    }

    public static CategoriaConsumo? Clasificar(IReadOnlyList<CategoriaConsumo> categorias, decimal m3)
    {
        if (categorias.Count == 0) return null;
        return categorias.FirstOrDefault(c => m3 >= c.M3Desde && (c.M3Hasta is null || m3 < c.M3Hasta))
               ?? categorias[^1];
    }

    public static string? MotivoDudosa(decimal m3, decimal? promedio)
    {
        if (promedio is > 0 && m3 > promedio * 2)
            return $"Consumo de {m3:0.###} m³, más del doble del promedio ({promedio:0.###} m³).";
        if (promedio is null or 0 && m3 > TopeSinHistoria)
            return $"Consumo de {m3:0.###} m³ sin historia previa: supera los {TopeSinHistoria:0} m³.";
        return null;
    }

    /// <summary>Promedio de los últimos tres consumos del predio en periodos anteriores; null si no hay ninguno.</summary>
    private async Task<decimal?> PromedioAnteriorAsync(int predioId, Periodo periodo, CancellationToken ct)
    {
        var anteriores = await (
            from c in udt.Consumos
            join p in udt.Periodos on c.PeriodoId equals p.Id
            where c.PredioId == predioId && p.Numero < periodo.Numero
            orderby p.Numero descending
            select c.M3).Take(3).ToListAsync(ct);
        return anteriores.Count == 0 ? null : anteriores.Average();
    }

    /// <summary>La lectura con la que se compara: la última registrada antes de este periodo para el mismo tramo, o la inicial del aparato.</summary>
    public async Task<decimal> LecturaAnteriorAsync(Periodo periodo, PredioMedidor tramo, CancellationToken ct)
    {
        var previa = await (
            from l in udt.Lecturas
            join p in udt.Periodos on l.PeriodoId equals p.Id
            where l.PredioMedidorId == tramo.Id && p.Numero < periodo.Numero
            orderby p.Numero descending
            select (decimal?)l.Valor).FirstOrDefaultAsync(ct);
        if (previa is decimal v) return v;

        return await udt.Medidores.Where(m => m.Id == tramo.MedidorId).Select(m => m.LecturaInicial).FirstOrDefaultAsync(ct);
    }

    /// <summary>Lecturas anteriores de varios tramos de una vez, para la pantalla y la plantilla.</summary>
    public async Task<Dictionary<int, decimal>> LecturasAnterioresAsync(Periodo periodo, IReadOnlyList<PredioMedidor> tramos, CancellationToken ct)
    {
        var ids = tramos.Select(t => t.Id).ToList();
        var previas = await (
            from l in udt.Lecturas
            join p in udt.Periodos on l.PeriodoId equals p.Id
            where ids.Contains(l.PredioMedidorId) && p.Numero < periodo.Numero
            select new { l.PredioMedidorId, p.Numero, l.Valor }).ToListAsync(ct);
        var porTramo = previas.GroupBy(x => x.PredioMedidorId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Numero).First().Valor);

        var medidorIds = tramos.Where(t => !porTramo.ContainsKey(t.Id)).Select(t => t.MedidorId).Distinct().ToList();
        var iniciales = await udt.Medidores.Where(m => medidorIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.LecturaInicial, ct);

        var resultado = new Dictionary<int, decimal>();
        foreach (var t in tramos)
            resultado[t.Id] = porTramo.TryGetValue(t.Id, out var v) ? v : iniciales.GetValueOrDefault(t.MedidorId);
        return resultado;
    }

    public async Task<ResultadoLecturaDto> ResultadoDeAsync(Lectura lectura, bool corregida, CancellationToken ct)
    {
        var consumo = await udt.Consumos.FirstOrDefaultAsync(c => c.LecturaId == lectura.Id, ct);
        CategoriaConsumo? categoria = consumo?.CategoriaConsumoId is int cid
            ? await udt.CategoriasConsumo.FirstOrDefaultAsync(c => c.Id == cid, ct)
            : null;
        var dudosa = lectura.Estado == EstadoLectura.Dudosa;
        return new ResultadoLecturaDto(
            true,
            corregida ? "Lectura corregida." : "Lectura registrada.",
            lectura.Id,
            consumo?.LecturaAnterior,
            consumo?.M3,
            categoria?.Nombre,
            categoria?.Color,
            consumo?.Desperdicio ?? false,
            lectura.Estado.ToString(),
            corregida,
            dudosa,
            dudosa ? lectura.Observacion : null);
    }
}
