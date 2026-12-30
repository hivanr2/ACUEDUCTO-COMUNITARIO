using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Suscriptores;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Facturacion;

/// <summary>Listado paginado de facturas, con filtros opcionales.</summary>
public sealed record ListarFacturas(
    int? PeriodoId = null, int? PredioId = null, EstadoFactura? Estado = null, string? Texto = null,
    int Pagina = 1, int Tamano = 50) : IConsulta<ListaFacturasDto>;

public sealed class ListarFacturasManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ListarFacturas, ListaFacturasDto>
{
    public async Task<ListaFacturasDto> ManejarAsync(ListarFacturas consulta, CancellationToken ct)
    {
        var query = udt.Facturas.AsQueryable();
        if (consulta.PeriodoId is int periodoId) query = query.Where(f => f.PeriodoId == periodoId);
        if (consulta.PredioId is int predioId) query = query.Where(f => f.PredioId == predioId);
        if (consulta.Estado is EstadoFactura estado) query = query.Where(f => f.Estado == estado);
        if (!string.IsNullOrWhiteSpace(consulta.Texto))
        {
            var texto = consulta.Texto.Trim();
            var esNumero = long.TryParse(texto, out var numero);
            query = query.Where(f =>
                (esNumero && f.Numero == numero) ||
                f.PredioCodigo.Contains(texto) ||
                f.SuscriptorNombre.Contains(texto) ||
                f.Direccion.Contains(texto));
        }

        var total = await query.CountAsync(ct);
        var tamano = Math.Clamp(consulta.Tamano, 1, 500);
        var pagina = Math.Max(1, consulta.Pagina);

        var filas = await query
            .OrderByDescending(f => f.Numero)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .Join(udt.Periodos, f => f.PeriodoId, p => p.Id, (f, p) => new FacturaResumenDto(
                f.Id, f.Numero, p.Nombre, f.PredioCodigo, f.SuscriptorNombre, f.EmisionUtc, f.Vencimiento,
                f.ConsumoM3, f.Total, f.Saldo, f.Estado.ToString(), f.HashPdf != null, f.SinAutorizacionDatos))
            .ToListAsync(ct);

        return new ListaFacturasDto(filas, total);
    }
}

/// <summary>La factura completa: detalles, notas de ajuste y pagos aplicados.</summary>
public sealed record ObtenerFactura(int FacturaId) : IConsulta<FacturaDto?>;

public sealed class ObtenerFacturaManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ObtenerFactura, FacturaDto?>
{
    public async Task<FacturaDto?> ManejarAsync(ObtenerFactura consulta, CancellationToken ct)
    {
        var factura = await udt.Facturas.Include(f => f.Detalles).AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == consulta.FacturaId, ct);
        if (factura is null) return null;

        var periodo = await udt.Periodos.FirstAsync(p => p.Id == factura.PeriodoId, ct);
        var notas = await udt.NotasAjuste.Where(n => n.FacturaId == factura.Id).OrderBy(n => n.FechaUtc)
            .Select(n => new NotaAjusteDto(n.Id, n.Motivo, n.Valor, n.UsuarioId, n.FechaUtc))
            .ToListAsync(ct);
        var pagos = await udt.PagosAplicaciones.Where(a => a.FacturaId == factura.Id)
            .Join(udt.Pagos, a => a.PagoId, p => p.Id, (a, p) => new { p.Id, p.FechaUtc, a.Valor })
            .OrderBy(p => p.FechaUtc)
            .Select(p => new PagoAplicadoDto(p.Id, p.FechaUtc, p.Valor))
            .ToListAsync(ct);

        return Mapear(factura, periodo, notas, pagos);
    }

    public static FacturaDto Mapear(Factura f, Periodo periodo, IReadOnlyList<NotaAjusteDto> notas, IReadOnlyList<PagoAplicadoDto> pagos) =>
        new(f.Id, f.Numero, f.PeriodoId, periodo.Nombre, periodo.Inicio, periodo.Fin,
            f.PredioId, f.PredioCodigo, f.SuscriptorNombre, f.Direccion, f.Estrato,
            f.EmisionUtc, f.Vencimiento, f.Suspension,
            f.LecturaAnterior, f.LecturaActual, f.ConsumoM3,
            f.Subtotal, f.Subsidio, f.SaldoAnterior, f.Interes, f.Otros, f.Total, f.Saldo, f.Estado.ToString(),
            f.SinAutorizacionDatos, f.HashPdf,
            f.Detalles.OrderBy(d => d.Orden)
                .Select(d => new FacturaDetalleDto(d.ConceptoCodigo, d.ConceptoNombre, d.Rango?.ToString(), d.Cantidad, d.ValorUnitario, d.Valor))
                .ToList(),
            notas, pagos);
}

/// <summary>Resumen del periodo para la pantalla de facturación.</summary>
public sealed record ResumenFacturacionPeriodo(int PeriodoId) : IConsulta<ResumenFacturacionPeriodoDto?>;

public sealed class ResumenFacturacionPeriodoManejador(IUnidadDeTrabajo udt)
    : IManejadorConsulta<ResumenFacturacionPeriodo, ResumenFacturacionPeriodoDto?>
{
    public async Task<ResumenFacturacionPeriodoDto?> ManejarAsync(ResumenFacturacionPeriodo consulta, CancellationToken ct)
    {
        var periodo = await udt.Periodos.FirstOrDefaultAsync(p => p.Id == consulta.PeriodoId, ct);
        if (periodo is null) return null;

        var activos = await udt.Predios.CountAsync(p => p.Estado == EstadoPredio.Activo, ct);
        var conConsumo = await udt.Consumos.CountAsync(c => c.PeriodoId == periodo.Id, ct);
        var facturas = await udt.Facturas
            .Where(f => f.PeriodoId == periodo.Id && f.Estado != EstadoFactura.Anulada)
            .Select(f => new { f.Total, f.Saldo })
            .ToListAsync(ct);

        return new ResumenFacturacionPeriodoDto(periodo.Id, periodo.Nombre, periodo.Estado.ToString(), activos, conConsumo,
            facturas.Count, facturas.Sum(f => f.Total), facturas.Sum(f => f.Saldo));
    }
}

/// <summary>Lo que un predio debe: sus facturas con saldo y el total.</summary>
public sealed record EstadoDeCuentaDelPredio(int PredioId) : IConsulta<CuentaDelPredioDto?>;

public sealed class EstadoDeCuentaDelPredioManejador(IUnidadDeTrabajo udt)
    : IManejadorConsulta<EstadoDeCuentaDelPredio, CuentaDelPredioDto?>
{
    public async Task<CuentaDelPredioDto?> ManejarAsync(EstadoDeCuentaDelPredio consulta, CancellationToken ct)
    {
        var predio = await udt.Predios.FirstOrDefaultAsync(p => p.Id == consulta.PredioId, ct);
        if (predio is null) return null;

        var facturas = await udt.Facturas
            .Where(f => f.PredioId == predio.Id && f.Estado != EstadoFactura.Anulada && f.Saldo > 0)
            .OrderBy(f => f.Numero)
            .Join(udt.Periodos, f => f.PeriodoId, p => p.Id, (f, p) => new FacturaResumenDto(
                f.Id, f.Numero, p.Nombre, f.PredioCodigo, f.SuscriptorNombre, f.EmisionUtc, f.Vencimiento,
                f.ConsumoM3, f.Total, f.Saldo, f.Estado.ToString(), f.HashPdf != null, f.SinAutorizacionDatos))
            .ToListAsync(ct);

        return new CuentaDelPredioDto(predio.Id, predio.Codigo, facturas.Sum(f => f.Saldo), facturas);
    }
}
