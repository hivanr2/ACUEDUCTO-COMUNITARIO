using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Tarifas;

namespace AcueductoComunitario.Dominio.Facturacion;

public enum EstadoFactura
{
    Emitida = 1,
    PagadaParcial = 2,
    Pagada = 3,
    Anulada = 4
}

/// <summary>
/// La factura de un predio en un periodo. INMUTABLE tras emitirse: los valores no cambian, la tarifa
/// con que se liquidó queda congelada en <see cref="TarifaAplicadaJson"/>, y corregir es emitir una
/// <see cref="NotaAjuste"/>. Lo único que se mueve es el saldo, por pagos y notas, y con él el estado.
/// </summary>
public class Factura : EntidadDeAcueducto
{
    /// <summary>Consecutivo por acueducto, sin huecos.</summary>
    public long Numero { get; set; }
    public int PeriodoId { get; set; }
    public int PredioId { get; set; }
    public int SuscriptorId { get; set; }
    public DateTime EmisionUtc { get; set; }
    public DateOnly Vencimiento { get; set; }
    public DateOnly Suspension { get; set; }

    public decimal LecturaAnterior { get; set; }
    public decimal LecturaActual { get; set; }
    public decimal ConsumoM3 { get; set; }

    /// <summary>Servicio del periodo antes de subsidio o contribución: cargo fijo más consumo.</summary>
    public decimal Subtotal { get; set; }
    /// <summary>Negativo si es subsidio, positivo si es contribución.</summary>
    public decimal Subsidio { get; set; }
    public decimal SaldoAnterior { get; set; }
    public decimal Interes { get; set; }
    /// <summary>Otros conceptos del periodo (reconexión, matrícula, cuota de acuerdo).</summary>
    public decimal Otros { get; set; }
    public decimal Total { get; set; }
    public decimal Saldo { get; set; }
    public EstadoFactura Estado { get; set; } = EstadoFactura.Emitida;

    /// <summary>Copia completa de la tarifa aplicada; una tarifa nueva nunca cambia esta factura.</summary>
    public string TarifaAplicadaJson { get; set; } = string.Empty;
    public int TarifaId { get; set; }
    /// <summary>SHA-256 del PDF emitido, para probar que el documento entregado es el emitido.</summary>
    public string? HashPdf { get; set; }
    public string? RutaPdf { get; set; }

    /// <summary>Datos del predio y del suscriptor congelados al emitir, para que la factura se lea igual aunque cambien.</summary>
    public string PredioCodigo { get; set; } = string.Empty;
    public string SuscriptorNombre { get; set; } = string.Empty;
    public string Direccion { get; set; } = string.Empty;
    public int Estrato { get; set; }
    /// <summary>true si el predio no tenía autorización de datos vigente (Ley 1581) al emitir; se avisa, no se bloquea.</summary>
    public bool SinAutorizacionDatos { get; set; }

    public List<FacturaDetalle> Detalles { get; set; } = [];

    public bool Vencida(DateOnly hoy) => Saldo > 0 && hoy > Vencimiento;

    /// <summary>Aplica un pago o una nota al saldo y recalcula el estado. Único punto que mueve el saldo.</summary>
    public void AbonarSaldo(decimal valor)
    {
        if (Estado == EstadoFactura.Anulada) throw new ExcepcionDominio($"La factura {Numero} está anulada.");
        if (valor <= 0) throw new ExcepcionDominio("El abono debe ser positivo.");
        if (valor > Saldo + 0.005m) throw new ExcepcionDominio($"El abono {valor:N2} supera el saldo {Saldo:N2} de la factura {Numero}.");
        Saldo = Math.Max(0, Saldo - valor);
        Estado = Saldo == 0 ? EstadoFactura.Pagada : EstadoFactura.PagadaParcial;
    }

    /// <summary>Devuelve al saldo lo que una reversión de pago retira. </summary>
    public void RestituirSaldo(decimal valor)
    {
        if (valor <= 0) throw new ExcepcionDominio("El valor a restituir debe ser positivo.");
        Saldo += valor;
        Estado = Saldo >= Total ? EstadoFactura.Emitida : EstadoFactura.PagadaParcial;
    }

    /// <summary>Una nota de ajuste mueve el saldo en cualquier sentido; el total emitido no cambia.</summary>
    public void AplicarNota(NotaAjuste nota)
    {
        if (Estado == EstadoFactura.Anulada) throw new ExcepcionDominio($"La factura {Numero} está anulada.");
        var nuevo = Saldo + nota.Valor;
        if (nuevo < 0) throw new ExcepcionDominio("La nota dejaría la factura con saldo negativo; el excedente es un saldo a favor, no una nota.");
        Saldo = nuevo;
        Estado = Saldo == 0 ? EstadoFactura.Pagada : (Saldo < Total ? EstadoFactura.PagadaParcial : EstadoFactura.Emitida);
    }

    public void Anular()
    {
        if (Saldo != Total) throw new ExcepcionDominio("Una factura con pagos aplicados no se anula: reverse los pagos primero.");
        Estado = EstadoFactura.Anulada;
        Saldo = 0;
    }
}

/// <summary>Línea de la factura: concepto, rango si es consumo, cantidad, valor unitario y valor.</summary>
public class FacturaDetalle : EntidadDeAcueducto
{
    public int FacturaId { get; set; }
    public string ConceptoCodigo { get; set; } = string.Empty;
    public string ConceptoNombre { get; set; } = string.Empty;
    public TipoRango? Rango { get; set; }
    public decimal Cantidad { get; set; }
    public decimal ValorUnitario { get; set; }
    public decimal Valor { get; set; }
    public int Orden { get; set; }
}

/// <summary>La única forma de corregir una factura emitida. Valor negativo descuenta; positivo cobra más.</summary>
public class NotaAjuste : EntidadDeAcueducto
{
    public int FacturaId { get; set; }
    public string Motivo { get; set; } = string.Empty;
    public decimal Valor { get; set; }
    public string UsuarioId { get; set; } = string.Empty;
    public DateTime FechaUtc { get; set; }

    public static NotaAjuste Crear(int acueductoId, int facturaId, string motivo, decimal valor, string usuarioId, DateTime ahoraUtc)
    {
        if (string.IsNullOrWhiteSpace(motivo)) throw new ExcepcionDominio("La nota de ajuste necesita motivo.");
        if (valor == 0) throw new ExcepcionDominio("La nota de ajuste necesita un valor distinto de cero.");
        return new NotaAjuste { AcueductoId = acueductoId, FacturaId = facturaId, Motivo = motivo.Trim(), Valor = valor, UsuarioId = usuarioId, FechaUtc = ahoraUtc };
    }
}

public enum CanalEnvio
{
    Correo = 1,
    WhatsApp = 2
}

public enum EstadoEnvio
{
    Pendiente = 1,
    Enviado = 2,
    Fallido = 3
}

/// <summary>Registro de cada intento de enviar la factura por correo o WhatsApp.</summary>
public class EnvioFactura : EntidadDeAcueducto
{
    public int FacturaId { get; set; }
    public CanalEnvio Canal { get; set; }
    public string Destinatario { get; set; } = string.Empty;
    public EstadoEnvio Estado { get; set; } = EstadoEnvio.Pendiente;
    public int Intentos { get; set; }
    public DateTime? UltimoIntentoUtc { get; set; }
    public string? Error { get; set; }
}
