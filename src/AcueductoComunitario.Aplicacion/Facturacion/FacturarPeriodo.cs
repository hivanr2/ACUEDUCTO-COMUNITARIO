using System.Text.Json;
using System.Text.Json.Serialization;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Facturacion;

/// <summary>
/// Facturación masiva del periodo: una factura inmutable por predio activo, numerada en consecutivo
/// por acueducto, liquidada con la tarifa vigente al fin del periodo y con la tarifa congelada adentro.
/// Idempotente: volver a correrla solo factura los predios que todavía no tienen factura en el periodo.
/// </summary>
public sealed record FacturarPeriodo(int PeriodoId) : IComando<InformeFacturacionDto>;

public sealed class FacturarPeriodoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IReloj reloj)
    : IManejadorComando<FacturarPeriodo, InformeFacturacionDto>
{
    /// <summary>Facturas por transacción: lotes cortos para no sostener una transacción de minutos, sin saltar ni repetir números.</summary>
    public const int TamanoLote = 200;

    internal static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false
    };

    public async Task<InformeFacturacionDto> ManejarAsync(FacturarPeriodo comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId)
            return InformeFacturacionDto.Fallo(comando.PeriodoId, "No hay un acueducto en contexto.");

        var periodo = await udt.Periodos.FirstOrDefaultAsync(p => p.Id == comando.PeriodoId, ct);
        if (periodo is null)
            return InformeFacturacionDto.Fallo(comando.PeriodoId, "El periodo no existe.");
        if (periodo.Estado == EstadoPeriodo.Cerrado)
            return InformeFacturacionDto.Fallo(periodo.Id, $"El periodo {periodo.Nombre} está cerrado: no admite facturación.");

        var fin = periodo.Fin;
        var tarifa = await udt.Tarifas
            .Include(t => t.CargosFijos).Include(t => t.Rangos).Include(t => t.Subsidios)
            .Where(t => t.Estado == EstadoTarifa.Vigente && t.VigenteDesde <= fin && (t.VigenteHasta == null || t.VigenteHasta >= fin))
            .OrderByDescending(t => t.VigenteDesde)
            .FirstOrDefaultAsync(ct);
        if (tarifa is null)
            return InformeFacturacionDto.Fallo(periodo.Id, $"No hay una tarifa vigente para el {fin:dd/MM/yyyy}, fin del periodo {periodo.Nombre}. Ponga una vigente en Configuración → Tarifas.");

        var predios = await udt.Predios
            .Where(p => p.Estado == EstadoPredio.Activo)
            .OrderBy(p => p.Codigo)
            .ToListAsync(ct);
        var suscriptores = await udt.Suscriptores
            .Where(s => predios.Select(p => p.SuscriptorId).Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, ct);
        var consumos = await udt.Consumos
            .Where(c => c.PeriodoId == periodo.Id)
            .ToDictionaryAsync(c => c.PredioId, ct);
        var yaFacturados = await udt.Facturas
            .Where(f => f.PeriodoId == periodo.Id && f.Estado != EstadoFactura.Anulada)
            .Select(f => f.PredioId)
            .ToHashSetAsync(ct);

        // Saldos pendientes de periodos anteriores, por predio: lo adeudado y lo ya vencido.
        var inicio = periodo.Inicio;
        // Se suma en memoria: son pocas filas con saldo, y así la cuenta es la misma en SQL Server y en SQLite.
        var saldos = (await udt.Facturas
                .Where(f => f.PeriodoId != periodo.Id && f.Estado != EstadoFactura.Anulada && f.Saldo > 0)
                .Select(f => new { f.PredioId, f.Saldo, f.Vencimiento })
                .ToListAsync(ct))
            .GroupBy(f => f.PredioId)
            .ToDictionary(g => g.Key, g => new
            {
                Saldo = g.Sum(f => f.Saldo),
                Vencido = g.Where(f => f.Vencimiento < inicio).Sum(f => f.Saldo)
            });

        var autorizadosPorDocumento = await udt.AutorizacionesDatos
            .Where(a => a.SupresionSolicitada == null)
            .Select(a => a.DocumentoTitular)
            .ToHashSetAsync(ct);
        var autorizadosPorPredio = await udt.AutorizacionesDatos
            .Where(a => a.SupresionSolicitada == null && a.PredioId != null)
            .Select(a => a.PredioId!.Value)
            .ToHashSetAsync(ct);

        var pendientes = predios.Where(p => !yaFacturados.Contains(p.Id)).ToList();
        var saltados = new List<string>();
        var sinConsumo = 0;
        var emitidas = 0;
        decimal totalFacturado = 0;
        long? primerNumero = null, ultimoNumero = null;
        var ahora = reloj.AhoraUtc;

        foreach (var lote in pendientes.Chunk(TamanoLote))
        {
            await udt.EjecutarEnTransaccionAsync(async ctx =>
            {
                var numero = await udt.Facturas.MaxAsync(f => (long?)f.Numero, ctx) ?? 0;
                var emitidasDelLote = new List<Factura>();
                foreach (var predio in lote)
                {
                    if (!suscriptores.TryGetValue(predio.SuscriptorId, out var suscriptor))
                    {
                        saltados.Add($"{predio.Codigo}: el suscriptor no existe.");
                        continue;
                    }

                    consumos.TryGetValue(predio.Id, out var consumo);
                    if (consumo is null) sinConsumo++;
                    var m3 = consumo?.M3 ?? 0;

                    Liquidacion liquidacion;
                    try
                    {
                        liquidacion = Liquidador.Liquidar(tarifa, predio.Estrato, predio.CategoriaUso, m3, periodo.Meses);
                    }
                    catch (ExcepcionDominio ex)
                    {
                        saltados.Add($"{predio.Codigo}: {ex.Message}");
                        continue;
                    }

                    saldos.TryGetValue(predio.Id, out var saldo);
                    var saldoAnterior = saldo?.Saldo ?? 0;
                    var interes = Liquidador.InteresMora(saldo?.Vencido ?? 0, tarifa.TasaInteresMoraMensual, periodo.Meses);
                    const decimal otros = 0;
                    var total = Liquidador.Redondear(liquidacion.ValorServicio + saldoAnterior + interes + otros);

                    numero++;
                    var factura = new Factura
                    {
                        AcueductoId = acueductoId,
                        Numero = numero,
                        PeriodoId = periodo.Id,
                        PredioId = predio.Id,
                        SuscriptorId = suscriptor.Id,
                        TarifaId = tarifa.Id,
                        EmisionUtc = ahora,
                        Vencimiento = periodo.PagoOportuno,
                        Suspension = periodo.Suspension,
                        LecturaAnterior = consumo?.LecturaAnterior ?? 0,
                        LecturaActual = consumo?.LecturaActual ?? 0,
                        ConsumoM3 = m3,
                        Subtotal = liquidacion.Subtotal,
                        Subsidio = liquidacion.Subsidio,
                        SaldoAnterior = saldoAnterior,
                        Interes = interes,
                        Otros = otros,
                        Total = total,
                        Saldo = total,
                        Estado = EstadoFactura.Emitida,
                        TarifaAplicadaJson = JsonSerializer.Serialize(liquidacion.TarifaAplicada, Json),
                        PredioCodigo = predio.Codigo,
                        SuscriptorNombre = suscriptor.Nombre,
                        Direccion = predio.Direccion,
                        Estrato = predio.Estrato,
                        SinAutorizacionDatos = !autorizadosPorPredio.Contains(predio.Id) && !autorizadosPorDocumento.Contains(suscriptor.NumeroDocumento)
                    };

                    var orden = 1;
                    foreach (var linea in liquidacion.Lineas)
                        factura.Detalles.Add(new FacturaDetalle
                        {
                            AcueductoId = acueductoId,
                            ConceptoCodigo = linea.ConceptoCodigo,
                            ConceptoNombre = linea.ConceptoNombre,
                            Rango = linea.Rango,
                            Cantidad = linea.Cantidad,
                            ValorUnitario = linea.ValorUnitario,
                            Valor = linea.Valor,
                            Orden = orden++
                        });
                    if (saldoAnterior != 0)
                        factura.Detalles.Add(new FacturaDetalle
                        {
                            AcueductoId = acueductoId, ConceptoCodigo = Concepto.Codigos.SaldoAnterior, ConceptoNombre = "Saldo anterior",
                            Cantidad = 1, ValorUnitario = saldoAnterior, Valor = saldoAnterior, Orden = orden++
                        });
                    if (interes != 0)
                        factura.Detalles.Add(new FacturaDetalle
                        {
                            AcueductoId = acueductoId, ConceptoCodigo = Concepto.Codigos.InteresMora, ConceptoNombre = "Interés de mora",
                            Cantidad = 1, ValorUnitario = interes, Valor = interes, Orden = orden++
                        });

                    udt.Agregar(factura);
                    emitidasDelLote.Add(factura);
                    emitidas++;
                    totalFacturado += total;
                    primerNumero ??= numero;
                    ultimoNumero = numero;
                }

                await udt.GuardarAsync(ctx);

                // Un saldo a favor que dejó un pago anterior se aplica de una a la factura recién emitida,
                // para que no se quede quieto mientras el suscriptor ve una factura con saldo.
                var conSaldoAFavor = await udt.Pagos
                    .Where(p => p.Estado == Dominio.Recaudo.EstadoPago.Aplicado && p.SaldoAFavor > 0)
                    .Select(p => p.PredioId).Distinct().ToListAsync(ctx);
                foreach (var factura in emitidasDelLote.Where(f => f.Saldo > 0 && conSaldoAFavor.Contains(f.PredioId)))
                    await Recaudo.AplicadorSaldoAFavor.AplicarAsync(udt, factura.PredioId, [factura], ctx);
                if (conSaldoAFavor.Count > 0) await udt.GuardarAsync(ctx);
            }, ct);
        }

        if (periodo.Estado is EstadoPeriodo.Abierto or EstadoPeriodo.EnLecturas)
        {
            periodo.MarcarFacturado();
            await udt.GuardarAsync(ct);
        }

        return new InformeFacturacionDto(
            periodo.Id, periodo.Nombre, emitidas, sinConsumo, yaFacturados.Count, saltados, totalFacturado, primerNumero, ultimoNumero);
    }
}
