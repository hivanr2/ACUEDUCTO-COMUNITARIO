using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Recaudo;

public enum TipoMedioPago
{
    Efectivo = 1,
    Transferencia = 2,
    Qr = 3,
    Pasarela = 4
}

/// <summary>Efectivo, transferencia, QR bancario, pasarela. La cuenta PUC entra en la fase 5.</summary>
public class MedioPago : EntidadDeAcueducto
{
    public string Nombre { get; set; } = string.Empty;
    public TipoMedioPago Tipo { get; set; }
    public string? CuentaPuc { get; set; }
    /// <summary>Si exige número de comprobante (transferencia y QR sí; efectivo no).</summary>
    public bool ExigeComprobante { get; set; }
    public bool Activo { get; set; } = true;

    public static readonly (string Nombre, TipoMedioPago Tipo, bool ExigeComprobante)[] PorDefecto =
    [
        ("Efectivo", TipoMedioPago.Efectivo, false),
        ("Transferencia", TipoMedioPago.Transferencia, true),
        ("QR bancario", TipoMedioPago.Qr, true)
    ];
}

public enum EstadoCaja
{
    Abierta = 1,
    Cerrada = 2
}

/// <summary>Caja por cajero y jornada: apertura con base, cierre con esperado, contado y diferencia.</summary>
public class CajaSesion : EntidadDeAcueducto
{
    public string CajeroUsuarioId { get; set; } = string.Empty;
    public DateTime AperturaUtc { get; set; }
    public decimal Base { get; set; }
    public DateTime? CierreUtc { get; set; }
    /// <summary>Base más el efectivo recibido menos lo reversado, calculado al cerrar.</summary>
    public decimal? Esperado { get; set; }
    public decimal? Contado { get; set; }
    public decimal? Diferencia { get; set; }
    public EstadoCaja Estado { get; set; } = EstadoCaja.Abierta;
    public string? Observacion { get; set; }

    public static CajaSesion Abrir(int acueductoId, string cajeroUsuarioId, decimal baseInicial, DateTime ahoraUtc)
    {
        if (baseInicial < 0) throw new ExcepcionDominio("La base no puede ser negativa.");
        return new CajaSesion { AcueductoId = acueductoId, CajeroUsuarioId = cajeroUsuarioId, Base = baseInicial, AperturaUtc = ahoraUtc };
    }

    public void Cerrar(decimal esperado, decimal contado, DateTime ahoraUtc, string? observacion)
    {
        if (Estado == EstadoCaja.Cerrada) throw new ExcepcionDominio("La caja ya está cerrada.");
        Esperado = esperado;
        Contado = contado;
        Diferencia = contado - esperado;
        CierreUtc = ahoraUtc;
        Estado = EstadoCaja.Cerrada;
        Observacion = observacion;
    }
}

public enum OrigenPago
{
    Oficina = 1,
    Portal = 2,
    Pasarela = 3
}

public enum EstadoPago
{
    Aplicado = 1,
    Reversado = 2,
    /// <summary>La reversión misma: un pago negativo que referencia al original.</summary>
    Reversion = 3
}

/// <summary>
/// Un pago de un predio. Se aplica a sus facturas de la más antigua a la más reciente (FIFO); lo que
/// sobra queda como saldo a favor. No se borra: se reversa con otro pago que lo referencia.
/// El comprobante es único por medio de pago, así un QR no se registra dos veces.
/// </summary>
public class Pago : EntidadDeAcueducto
{
    public int PredioId { get; set; }
    public DateTime FechaUtc { get; set; }
    public decimal Valor { get; set; }
    public int MedioPagoId { get; set; }
    public string? Comprobante { get; set; }
    public int? CajaSesionId { get; set; }
    public OrigenPago Origen { get; set; } = OrigenPago.Oficina;
    public EstadoPago Estado { get; set; } = EstadoPago.Aplicado;
    public int? ReversaDeId { get; set; }
    public string UsuarioId { get; set; } = string.Empty;
    /// <summary>Parte del pago que no alcanzó factura y quedó a favor del predio.</summary>
    public decimal SaldoAFavor { get; set; }
    public string? Observacion { get; set; }

    public List<PagoAplicacion> Aplicaciones { get; set; } = [];

    public static Pago Registrar(int acueductoId, int predioId, decimal valor, int medioPagoId, string? comprobante,
        int? cajaSesionId, OrigenPago origen, string usuarioId, DateTime ahoraUtc)
    {
        if (valor <= 0) throw new ExcepcionDominio("El valor del pago debe ser positivo.");
        return new Pago
        {
            AcueductoId = acueductoId,
            PredioId = predioId,
            Valor = valor,
            MedioPagoId = medioPagoId,
            Comprobante = string.IsNullOrWhiteSpace(comprobante) ? null : comprobante.Trim(),
            CajaSesionId = cajaSesionId,
            Origen = origen,
            UsuarioId = usuarioId,
            FechaUtc = ahoraUtc
        };
    }
}

/// <summary>Cuánto de un pago se aplicó a cada factura.</summary>
public class PagoAplicacion : EntidadDeAcueducto
{
    public int PagoId { get; set; }
    public int FacturaId { get; set; }
    public decimal Valor { get; set; }
}
