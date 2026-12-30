using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Recaudo;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Recaudo;

// ─── Registrar ─────────────────────────────────────────────────────────────────

public sealed record RegistrarPago(int PredioId, decimal Valor, int MedioPagoId, string? Comprobante, string? Observacion,
    OrigenPago Origen = OrigenPago.Oficina) : IComando<ResultadoPagoDto>;

public sealed class RegistrarPagoValidador : AbstractValidator<RegistrarPago>
{
    public RegistrarPagoValidador()
    {
        RuleFor(c => c.Valor).GreaterThan(0).WithMessage("El valor del pago debe ser mayor que cero.");
        RuleFor(c => c.Comprobante).MaximumLength(60);
        RuleFor(c => c.Observacion).MaximumLength(500);
    }
}

/// <summary>
/// Registra un pago y lo aplica FIFO a las facturas del predio. Si el predio tenía saldo a favor de pagos
/// anteriores, ese saldo se aplica PRIMERO (y se descuenta de los pagos que lo tenían, del más antiguo al
/// más reciente); después entra el pago nuevo, y lo que sobre queda a favor. Todo o nada.
/// </summary>
public sealed class RegistrarPagoManejador(
    IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj, IValidator<RegistrarPago> validador)
    : IManejadorComando<RegistrarPago, ResultadoPagoDto>
{
    public async Task<ResultadoPagoDto> ManejarAsync(RegistrarPago comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoPagoDto.Error("No hay un acueducto en contexto.");
        if (usuario.UsuarioId is not string usuarioId) return ResultadoPagoDto.Error("No hay un usuario en sesión.");
        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoPagoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        var medio = await udt.MediosPago.FirstOrDefaultAsync(m => m.Id == comando.MedioPagoId, ct);
        if (medio is null || !medio.Activo) return ResultadoPagoDto.Error("El medio de pago no existe o está inactivo.");

        var comprobante = string.IsNullOrWhiteSpace(comando.Comprobante) ? null : comando.Comprobante.Trim();
        if (medio.ExigeComprobante && comprobante is null)
            return ResultadoPagoDto.Error($"El medio «{medio.Nombre}» exige el número de comprobante.");
        if (comprobante is not null)
        {
            var repetido = await udt.Pagos.FirstOrDefaultAsync(p => p.MedioPagoId == medio.Id && p.Comprobante == comprobante, ct);
            if (repetido is not null)
                return ResultadoPagoDto.Error($"El comprobante {comprobante} ya fue registrado el {repetido.FechaUtc:dd/MM/yyyy} por {repetido.Valor:N0} en el predio {await CodigoPredioAsync(repetido.PredioId, ct)}.");
        }

        int? cajaSesionId = null;
        if (medio.Tipo == TipoMedioPago.Efectivo)
        {
            var caja = await udt.CajasSesiones.FirstOrDefaultAsync(c => c.CajeroUsuarioId == usuarioId && c.Estado == EstadoCaja.Abierta, ct);
            if (caja is null) return ResultadoPagoDto.Error("Para recibir efectivo debe abrir su caja primero.");
            cajaSesionId = caja.Id;
        }

        if (!await udt.Predios.AnyAsync(p => p.Id == comando.PredioId, ct))
            return ResultadoPagoDto.Error("El predio no existe.");

        Pago pago;
        List<Abono> abonos;
        try
        {
            pago = Pago.Registrar(acueductoId, comando.PredioId, comando.Valor, medio.Id, comprobante, cajaSesionId,
                comando.Origen, usuarioId, reloj.AhoraUtc);
            pago.Observacion = string.IsNullOrWhiteSpace(comando.Observacion) ? null : comando.Observacion.Trim();
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoPagoDto.Error(ex.Message);
        }

        abonos = [];
        await udt.EjecutarEnTransaccionAsync(async t =>
        {
            var facturas = await FacturasPendientesAsync(comando.PredioId, t);

            // 1. El saldo a favor de pagos anteriores se gasta primero.
            await AplicadorSaldoAFavor.AplicarAsync(udt, comando.PredioId, facturas, t);

            // 2. El pago nuevo.
            var (lista, sobrante) = RepartoFifo.Repartir(pago.Valor, facturas.Select(f => new FacturaConSaldo(f.Id, f.Numero, f.Saldo)));
            foreach (var abono in lista)
            {
                var factura = facturas.Single(f => f.Id == abono.FacturaId);
                factura.AbonarSaldo(abono.Valor);
                pago.Aplicaciones.Add(new PagoAplicacion { AcueductoId = acueductoId, FacturaId = factura.Id, Valor = abono.Valor });
            }
            pago.SaldoAFavor = sobrante;
            udt.Agregar(pago);
            await udt.GuardarAsync(t);
            abonos = lista.ToList();
        }, ct);

        return new ResultadoPagoDto(true, null, pago.Id,
            abonos.Select(a => new PagoAplicacionDto(a.FacturaId, a.Numero, a.Valor)).ToList(), pago.SaldoAFavor);
    }

    private Task<List<Factura>> FacturasPendientesAsync(int predioId, CancellationToken ct) =>
        udt.Facturas
            .Where(f => f.PredioId == predioId && f.Saldo > 0 && f.Estado != EstadoFactura.Anulada)
            .OrderBy(f => f.Vencimiento).ThenBy(f => f.Numero)
            .ToListAsync(ct);

    private async Task<string> CodigoPredioAsync(int predioId, CancellationToken ct) =>
        await udt.Predios.Where(p => p.Id == predioId).Select(p => p.Codigo).FirstOrDefaultAsync(ct) ?? predioId.ToString();
}

/// <summary>
/// Gasta el saldo a favor que el predio tenga en pagos anteriores (Aplicados, del más antiguo al más
/// reciente) sobre las facturas con saldo. Lo usa RegistrarPago, y puede llamarlo la facturación después
/// de emitir, para que un saldo a favor no se quede quieto mientras hay una factura nueva.
/// </summary>
public static class AplicadorSaldoAFavor
{
    public static async Task<List<Abono>> AplicarAsync(IUnidadDeTrabajo udt, int predioId, List<Factura> facturas, CancellationToken ct)
    {
        var aplicados = new List<Abono>();
        if (facturas.All(f => f.Saldo <= 0)) return aplicados;

        var conSaldo = await udt.Pagos
            .Where(p => p.PredioId == predioId && p.Estado == EstadoPago.Aplicado && p.SaldoAFavor > 0)
            .OrderBy(p => p.FechaUtc).ThenBy(p => p.Id)
            .ToListAsync(ct);

        foreach (var anterior in conSaldo)
        {
            var (abonos, sobrante) = RepartoFifo.Repartir(anterior.SaldoAFavor, facturas.Select(f => new FacturaConSaldo(f.Id, f.Numero, f.Saldo)));
            if (abonos.Count == 0) break;
            foreach (var abono in abonos)
            {
                facturas.Single(f => f.Id == abono.FacturaId).AbonarSaldo(abono.Valor);
                udt.Agregar(new PagoAplicacion { AcueductoId = anterior.AcueductoId, PagoId = anterior.Id, FacturaId = abono.FacturaId, Valor = abono.Valor });
                aplicados.Add(abono);
            }
            anterior.SaldoAFavor = sobrante;
        }
        return aplicados;
    }
}

/// <summary>Aplica el saldo a favor pendiente del predio a sus facturas con saldo, sin pago nuevo.</summary>
public sealed record AplicarSaldoAFavor(int PredioId) : IComando<ResultadoDto>;

public sealed class AplicarSaldoAFavorManejador(IUnidadDeTrabajo udt) : IManejadorComando<AplicarSaldoAFavor, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(AplicarSaldoAFavor comando, CancellationToken ct)
    {
        var cuantos = 0;
        await udt.EjecutarEnTransaccionAsync(async t =>
        {
            var facturas = await udt.Facturas
                .Where(f => f.PredioId == comando.PredioId && f.Saldo > 0 && f.Estado != EstadoFactura.Anulada)
                .OrderBy(f => f.Vencimiento).ThenBy(f => f.Numero)
                .ToListAsync(t);
            var abonos = await AplicadorSaldoAFavor.AplicarAsync(udt, comando.PredioId, facturas, t);
            cuantos = abonos.Count;
            if (cuantos > 0) await udt.GuardarAsync(t);
        }, ct);
        return ResultadoDto.Ok(cuantos);
    }
}

// ─── Reversar ──────────────────────────────────────────────────────────────────

public sealed record ReversarPago(int PagoId, string Motivo) : IComando<ResultadoDto>;

/// <summary>
/// Un pago no se borra: se reversa con otro pago de valor negativo que lo referencia, con las mismas
/// aplicaciones en negativo, y cada factura recupera su saldo. El original queda Reversado y conserva
/// sus valores. Si fue en efectivo y la caja ya cerró, se permite y queda dicho en la observación.
/// </summary>
public sealed class ReversarPagoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj)
    : IManejadorComando<ReversarPago, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(ReversarPago comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        if (usuario.UsuarioId is not string usuarioId) return ResultadoDto.Error("No hay un usuario en sesión.");
        if (string.IsNullOrWhiteSpace(comando.Motivo)) return ResultadoDto.Error("La reversión necesita motivo.");

        var original = await udt.Pagos.FirstOrDefaultAsync(p => p.Id == comando.PagoId, ct);
        if (original is null) return ResultadoDto.Error("El pago no existe.");
        if (original.Estado == EstadoPago.Reversado) return ResultadoDto.Error("Ese pago ya fue reversado.");
        if (original.Estado == EstadoPago.Reversion) return ResultadoDto.Error("Una reversión no se reversa.");

        var observacion = comando.Motivo.Trim();
        int? cajaSesionId = original.CajaSesionId;
        if (cajaSesionId is int cajaId)
        {
            var caja = await udt.CajasSesiones.FirstOrDefaultAsync(c => c.Id == cajaId, ct);
            if (caja is null || caja.Estado == EstadoCaja.Cerrada)
            {
                // La devolución del efectivo sale de la caja abierta de quien reversa, si tiene; si no, queda sin caja.
                var abierta = await udt.CajasSesiones.FirstOrDefaultAsync(c => c.CajeroUsuarioId == usuarioId && c.Estado == EstadoCaja.Abierta, ct);
                cajaSesionId = abierta?.Id;
                observacion += $" [Pago en efectivo de una caja ya cerrada ({caja?.CierreUtc:dd/MM/yyyy HH:mm} UTC); " +
                               (abierta is null ? "la devolución queda sin caja]" : "la devolución sale de la caja abierta de quien reversa]");
            }
        }

        int reversionId = 0;
        await udt.EjecutarEnTransaccionAsync(async t =>
        {
            var aplicaciones = await udt.PagosAplicaciones.Where(a => a.PagoId == original.Id).ToListAsync(t);
            var facturaIds = aplicaciones.Select(a => a.FacturaId).Distinct().ToList();
            var facturas = await udt.Facturas.Where(f => facturaIds.Contains(f.Id)).ToListAsync(t);

            var reversion = new Pago
            {
                AcueductoId = acueductoId,
                PredioId = original.PredioId,
                FechaUtc = reloj.AhoraUtc,
                Valor = -original.Valor,
                MedioPagoId = original.MedioPagoId,
                Comprobante = null, // el índice único del comprobante es por medio: el de la reversión va en la observación
                CajaSesionId = cajaSesionId,
                Origen = original.Origen,
                Estado = EstadoPago.Reversion,
                ReversaDeId = original.Id,
                UsuarioId = usuarioId,
                SaldoAFavor = -original.SaldoAFavor,
                Observacion = original.Comprobante is null ? observacion : $"{observacion} (comprobante {original.Comprobante})"
            };
            foreach (var a in aplicaciones)
            {
                facturas.Single(f => f.Id == a.FacturaId).RestituirSaldo(a.Valor);
                reversion.Aplicaciones.Add(new PagoAplicacion { AcueductoId = acueductoId, FacturaId = a.FacturaId, Valor = -a.Valor });
            }
            original.Estado = EstadoPago.Reversado;
            udt.Agregar(reversion);
            await udt.GuardarAsync(t);
            reversionId = reversion.Id;
        }, ct);

        return ResultadoDto.Ok(reversionId);
    }
}

// ─── Consultas ─────────────────────────────────────────────────────────────────

/// <summary>Predios por código, dirección, nombre o documento del suscriptor, para la pantalla de recaudo.</summary>
public sealed record BuscarPrediosParaRecaudo(string Texto, int Maximo = 20) : IConsulta<IReadOnlyList<PredioBuscadoDto>>;

public sealed class BuscarPrediosParaRecaudoManejador(IUnidadDeTrabajo udt)
    : IManejadorConsulta<BuscarPrediosParaRecaudo, IReadOnlyList<PredioBuscadoDto>>
{
    public async Task<IReadOnlyList<PredioBuscadoDto>> ManejarAsync(BuscarPrediosParaRecaudo consulta, CancellationToken ct)
    {
        var texto = consulta.Texto.Trim();
        if (texto.Length == 0) return [];
        return await udt.Predios
            .Join(udt.Suscriptores, p => p.SuscriptorId, s => s.Id, (p, s) => new { p, s })
            .Where(x => x.p.Codigo.Contains(texto) || x.p.Direccion.Contains(texto) || x.s.Nombre.Contains(texto) || x.s.NumeroDocumento.Contains(texto))
            .OrderBy(x => x.p.Codigo)
            .Take(consulta.Maximo)
            .Select(x => new PredioBuscadoDto(x.p.Id, x.p.Codigo, x.p.Direccion, x.s.Nombre, x.s.NumeroDocumento, x.p.Estado.ToString()))
            .ToListAsync(ct);
    }
}

public sealed record EstadoDeCuenta(int PredioId) : IConsulta<EstadoDeCuentaDto?>;

public sealed class EstadoDeCuentaManejador(IUnidadDeTrabajo udt, IReloj reloj) : IManejadorConsulta<EstadoDeCuenta, EstadoDeCuentaDto?>
{
    public async Task<EstadoDeCuentaDto?> ManejarAsync(EstadoDeCuenta consulta, CancellationToken ct)
    {
        var predio = await udt.Predios
            .Join(udt.Suscriptores, p => p.SuscriptorId, s => s.Id, (p, s) => new { p.Id, p.Codigo, p.Direccion, Suscriptor = s.Nombre })
            .FirstOrDefaultAsync(x => x.Id == consulta.PredioId, ct);
        if (predio is null) return null;

        var hoy = DateOnly.FromDateTime(reloj.AhoraUtc);
        var facturas = await udt.Facturas
            .Where(f => f.PredioId == consulta.PredioId && f.Saldo > 0 && f.Estado != EstadoFactura.Anulada)
            .Join(udt.Periodos, f => f.PeriodoId, p => p.Id, (f, p) => new { f, Periodo = p.Nombre })
            .OrderBy(x => x.f.Vencimiento).ThenBy(x => x.f.Numero)
            .Select(x => new FacturaPendienteDto(x.f.Id, x.f.Numero, x.Periodo, x.f.Vencimiento, x.f.Total, x.f.Saldo, false))
            .ToListAsync(ct);
        facturas = facturas.Select(f => f with { Vencida = hoy > f.Vencimiento }).ToList();

        var saldoAFavor = await udt.Pagos
            .Where(p => p.PredioId == consulta.PredioId && p.Estado == EstadoPago.Aplicado)
            .SumAsync(p => p.SaldoAFavor, ct);

        return new EstadoDeCuentaDto(predio.Id, predio.Codigo, predio.Direccion, predio.Suscriptor, facturas, facturas.Sum(f => f.Saldo), saldoAFavor);
    }
}

public sealed record PagosDelPredio(int PredioId, int Maximo = 100) : IConsulta<IReadOnlyList<PagoDto>>;

public sealed class PagosDelPredioManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<PagosDelPredio, IReadOnlyList<PagoDto>>
{
    public Task<IReadOnlyList<PagoDto>> ManejarAsync(PagosDelPredio consulta, CancellationToken ct) =>
        PagoConsultas.ListarAsync(udt, udt.Pagos.Where(p => p.PredioId == consulta.PredioId), consulta.Maximo, ct);
}

/// <summary>Pagos de un día, en la zona horaria del acueducto; del cajero en sesión o de todos.</summary>
public sealed record PagosDelDia(DateOnly Fecha, bool SoloMios = false) : IConsulta<IReadOnlyList<PagoDto>>;

public sealed class PagosDelDiaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario)
    : IManejadorConsulta<PagosDelDia, IReadOnlyList<PagoDto>>
{
    public async Task<IReadOnlyList<PagoDto>> ManejarAsync(PagosDelDia consulta, CancellationToken ct)
    {
        var zona = await udt.Acueductos.Where(a => a.Id == actual.AcueductoId).Select(a => a.ZonaHoraria).FirstOrDefaultAsync(ct) ?? "America/Bogota";
        var (desde, hasta) = PagoConsultas.RangoDelDiaUtc(consulta.Fecha, zona);
        var q = udt.Pagos.Where(p => p.FechaUtc >= desde && p.FechaUtc < hasta);
        if (consulta.SoloMios && usuario.UsuarioId is string u) q = q.Where(p => p.UsuarioId == u);
        return await PagoConsultas.ListarAsync(udt, q, 500, ct);
    }
}

public sealed record ObtenerPago(int PagoId) : IConsulta<PagoDto?>;

public sealed class ObtenerPagoManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ObtenerPago, PagoDto?>
{
    public async Task<PagoDto?> ManejarAsync(ObtenerPago consulta, CancellationToken ct) =>
        (await PagoConsultas.ListarAsync(udt, udt.Pagos.Where(p => p.Id == consulta.PagoId), 1, ct)).FirstOrDefault();
}

/// <summary>El recibo: el pago con sus abonos, el acueducto y lo que el predio sigue debiendo.</summary>
public sealed record ObtenerRecibo(int PagoId) : IConsulta<ReciboDto?>;

public sealed class ObtenerReciboManejador(IUnidadDeTrabajo udt, IAcueductoActual actual) : IManejadorConsulta<ObtenerRecibo, ReciboDto?>
{
    public async Task<ReciboDto?> ManejarAsync(ObtenerRecibo consulta, CancellationToken ct)
    {
        var pago = (await PagoConsultas.ListarAsync(udt, udt.Pagos.Where(p => p.Id == consulta.PagoId), 1, ct)).FirstOrDefault();
        if (pago is null) return null;
        var acueducto = await udt.Acueductos.FirstOrDefaultAsync(a => a.Id == actual.AcueductoId, ct);
        var saldo = await udt.Facturas
            .Where(f => f.PredioId == pago.PredioId && f.Estado != EstadoFactura.Anulada)
            .SumAsync(f => f.Saldo, ct);
        return new ReciboDto(acueducto?.Nombre ?? "Acueducto comunitario", acueducto?.Nit, acueducto?.Municipio, pago, saldo);
    }
}

public static class PagoConsultas
{
    public static async Task<IReadOnlyList<PagoDto>> ListarAsync(IUnidadDeTrabajo udt, IQueryable<Pago> pagos, int maximo, CancellationToken ct)
    {
        var filas = await pagos
            .OrderByDescending(p => p.FechaUtc).ThenByDescending(p => p.Id)
            .Take(maximo)
            .Join(udt.MediosPago, p => p.MedioPagoId, m => m.Id, (p, m) => new { p, Medio = m.Nombre })
            .Join(udt.Predios, x => x.p.PredioId, pr => pr.Id, (x, pr) => new { x.p, x.Medio, Codigo = pr.Codigo, pr.SuscriptorId })
            .Join(udt.Suscriptores, x => x.SuscriptorId, s => s.Id, (x, s) => new { x.p, x.Medio, x.Codigo, Suscriptor = s.Nombre })
            .ToListAsync(ct);
        if (filas.Count == 0) return [];

        var ids = filas.Select(f => f.p.Id).ToList();
        var aplicaciones = await udt.PagosAplicaciones.Where(a => ids.Contains(a.PagoId))
            .Join(udt.Facturas, a => a.FacturaId, f => f.Id, (a, f) => new { a.PagoId, a.FacturaId, f.Numero, a.Valor })
            .ToListAsync(ct);
        var porPago = aplicaciones.ToLookup(a => a.PagoId);

        return filas.Select(f => new PagoDto(
            f.p.Id, f.p.FechaUtc, f.p.Valor, f.p.MedioPagoId, f.Medio, f.p.Comprobante, f.p.Estado.ToString(), f.p.Origen.ToString(),
            f.p.SaldoAFavor, f.p.ReversaDeId, f.p.CajaSesionId, f.p.UsuarioId, f.p.Observacion, f.p.PredioId, f.Codigo, f.Suscriptor,
            porPago[f.p.Id].OrderBy(a => a.Numero).Select(a => new PagoAplicacionDto(a.FacturaId, a.Numero, a.Valor)).ToList()))
            .ToList();
    }

    /// <summary>[inicio, fin) en UTC del día civil en la zona del acueducto; si la zona no se reconoce, el día UTC.</summary>
    public static (DateTime Desde, DateTime Hasta) RangoDelDiaUtc(DateOnly fecha, string zonaHoraria)
    {
        var local = fecha.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        try
        {
            var zona = TimeZoneInfo.FindSystemTimeZoneById(zonaHoraria);
            var desde = TimeZoneInfo.ConvertTimeToUtc(local, zona);
            var hasta = TimeZoneInfo.ConvertTimeToUtc(local.AddDays(1), zona);
            return (desde, hasta);
        }
        catch (TimeZoneNotFoundException)
        {
            var desde = DateTime.SpecifyKind(local, DateTimeKind.Utc);
            return (desde, desde.AddDays(1));
        }
    }
}
