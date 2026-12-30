namespace AcueductoComunitario.Compartido.Contratos;

// ─── Medios de pago ────────────────────────────────────────────────────────────

public sealed record MedioPagoDto(int Id, string Nombre, string Tipo, bool ExigeComprobante, string? CuentaPuc, bool Activo);

public sealed record GuardarMedioPagoDto(string Nombre, string Tipo, bool ExigeComprobante, string? CuentaPuc);

// ─── Caja ──────────────────────────────────────────────────────────────────────

public sealed record TotalPorMedioDto(string Medio, string Tipo, int Cantidad, decimal Total);

public sealed record CajaSesionDto(
    int Id,
    string CajeroUsuarioId,
    DateTime AperturaUtc,
    decimal Base,
    DateTime? CierreUtc,
    decimal? Esperado,
    decimal? Contado,
    decimal? Diferencia,
    string Estado,
    string? Observacion,
    IReadOnlyList<TotalPorMedioDto> TotalesPorMedio)
{
    /// <summary>Lo que debería haber en efectivo si se cerrara ahora: base + efectivo recibido − efectivo reversado.</summary>
    public decimal EfectivoEsperadoAhora => Base + TotalesPorMedio.Where(t => t.Tipo == "Efectivo").Sum(t => t.Total);
}

// ─── Pagos ─────────────────────────────────────────────────────────────────────

public sealed record PredioBuscadoDto(int Id, string Codigo, string Direccion, string Suscriptor, string Documento, string Estado);

public sealed record FacturaPendienteDto(int Id, long Numero, string Periodo, DateOnly Vencimiento, decimal Total, decimal Saldo, bool Vencida);

public sealed record EstadoDeCuentaDto(
    int PredioId,
    string PredioCodigo,
    string Direccion,
    string Suscriptor,
    IReadOnlyList<FacturaPendienteDto> Facturas,
    decimal TotalAdeudado,
    decimal SaldoAFavor);

public sealed record PagoAplicacionDto(int FacturaId, long FacturaNumero, decimal Valor);

public sealed record PagoDto(
    int Id,
    DateTime FechaUtc,
    decimal Valor,
    int MedioPagoId,
    string Medio,
    string? Comprobante,
    string Estado,
    string Origen,
    decimal SaldoAFavor,
    int? ReversaDeId,
    int? CajaSesionId,
    string UsuarioId,
    string? Observacion,
    int PredioId,
    string PredioCodigo,
    string Suscriptor,
    IReadOnlyList<PagoAplicacionDto> Aplicaciones);

public sealed record RegistrarPagoDto(int PredioId, decimal Valor, int MedioPagoId, string? Comprobante, string? Observacion);

/// <summary>Resultado de registrar un pago: a qué facturas se abonó y cuánto quedó a favor.</summary>
public sealed record ResultadoPagoDto(bool Exito, string? Mensaje, int? PagoId, IReadOnlyList<PagoAplicacionDto> Aplicaciones, decimal SaldoAFavor)
{
    public static ResultadoPagoDto Error(string mensaje) => new(false, mensaje, null, [], 0);
}

/// <summary>Lo que lleva el recibo impreso.</summary>
public sealed record ReciboDto(
    string AcueductoNombre,
    string? AcueductoNit,
    string? AcueductoMunicipio,
    PagoDto Pago,
    decimal SaldoRestantePredio);
