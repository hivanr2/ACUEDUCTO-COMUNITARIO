namespace AcueductoComunitario.Compartido.Contratos;

/// <summary>Informe de una corrida de facturación del periodo. Con Error, no se emitió nada.</summary>
public sealed record InformeFacturacionDto(
    int PeriodoId,
    string Periodo,
    int FacturasEmitidas,
    int PrediosSinConsumo,
    int PrediosYaFacturados,
    IReadOnlyList<string> PrediosSaltados,
    decimal TotalFacturado,
    long? PrimerNumero,
    long? UltimoNumero,
    string? Error = null)
{
    public bool Exito => Error is null;
    public static InformeFacturacionDto Fallo(int periodoId, string error) => new(periodoId, string.Empty, 0, 0, 0, [], 0, null, null, error);
}

/// <summary>Fila del listado de facturas.</summary>
public sealed record FacturaResumenDto(
    int Id,
    long Numero,
    string Periodo,
    string PredioCodigo,
    string SuscriptorNombre,
    DateTime EmisionUtc,
    DateOnly Vencimiento,
    decimal ConsumoM3,
    decimal Total,
    decimal Saldo,
    string Estado,
    bool TienePdf,
    bool SinAutorizacionDatos);

public sealed record FacturaDetalleDto(
    string ConceptoCodigo, string ConceptoNombre, string? Rango, decimal Cantidad, decimal ValorUnitario, decimal Valor);

public sealed record NotaAjusteDto(int Id, string Motivo, decimal Valor, string UsuarioId, DateTime FechaUtc);

public sealed record PagoAplicadoDto(int PagoId, DateTime FechaUtc, decimal Valor);

/// <summary>La factura completa, para el detalle en pantalla y para el PDF.</summary>
public sealed record FacturaDto(
    int Id,
    long Numero,
    int PeriodoId,
    string Periodo,
    DateOnly PeriodoInicio,
    DateOnly PeriodoFin,
    int PredioId,
    string PredioCodigo,
    string SuscriptorNombre,
    string Direccion,
    int Estrato,
    DateTime EmisionUtc,
    DateOnly Vencimiento,
    DateOnly Suspension,
    decimal LecturaAnterior,
    decimal LecturaActual,
    decimal ConsumoM3,
    decimal Subtotal,
    decimal Subsidio,
    decimal SaldoAnterior,
    decimal Interes,
    decimal Otros,
    decimal Total,
    decimal Saldo,
    string Estado,
    bool SinAutorizacionDatos,
    string? HashPdf,
    IReadOnlyList<FacturaDetalleDto> Detalles,
    IReadOnlyList<NotaAjusteDto> Notas,
    IReadOnlyList<PagoAplicadoDto> Pagos);

/// <summary>Lo que el generador de PDF necesita del acueducto, además de la factura.</summary>
public sealed record AcueductoEnFacturaDto(string Nombre, string? Nit, string? Municipio, string? Departamento, string? CuentaBancariaQr);

public sealed record FacturaPdfDto(FacturaDto Factura, AcueductoEnFacturaDto Acueducto);

public sealed record ListaFacturasDto(IReadOnlyList<FacturaResumenDto> Filas, int Total);

public sealed record ResumenFacturacionPeriodoDto(
    int PeriodoId, string Periodo, string Estado, int PrediosActivos, int PrediosConConsumo, int FacturasEmitidas, decimal TotalFacturado, decimal SaldoPendiente);

public sealed record CuentaDelPredioDto(int PredioId, string PredioCodigo, decimal TotalAdeudado, IReadOnlyList<FacturaResumenDto> FacturasConSaldo);

/// <summary>Resultado de comparar la facturación de un periodo con la planilla de Excel anterior.</summary>
public sealed record AuditoriaExcelDto(
    int PeriodoId,
    int PrediosComparados,
    int PrediosConDiferencias,
    IReadOnlyList<string> ColumnasComparadas,
    IReadOnlyList<DiferenciaExcelDto> Diferencias,
    IReadOnlyList<string> EnLaHojaSinFactura,
    IReadOnlyList<string> FacturadosSinFilaEnLaHoja,
    decimal TotalHoja,
    decimal TotalSistema,
    string? Mensaje = null)
{
    public bool Exito => Mensaje is null;
    public bool SinDiferencias => Exito && Diferencias.Count == 0 && EnLaHojaSinFactura.Count == 0 && FacturadosSinFilaEnLaHoja.Count == 0;
    public static AuditoriaExcelDto Error(string mensaje) => new(0, 0, 0, [], [], [], [], 0, 0, mensaje);
}

public sealed record DiferenciaExcelDto(string PredioCodigo, long NumeroFactura, string Campo, decimal ValorHoja, decimal ValorSistema, decimal Diferencia);
