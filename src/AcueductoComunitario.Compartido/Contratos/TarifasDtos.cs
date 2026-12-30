namespace AcueductoComunitario.Compartido.Contratos;

// Tarifas por rangos con vigencia. Los enumerados viajan como texto (Compartido no conoce el dominio).

public sealed record TarifaResumenDto(
    int Id, string Nombre, DateOnly VigenteDesde, DateOnly? VigenteHasta, string Estado, decimal TasaInteresMoraMensual);

public sealed record CargoFijoDto(int Estrato, string CategoriaUso, decimal Valor);

public sealed record RangoTarifaDto(string Tipo, decimal M3Desde, decimal? M3Hasta, decimal ValorM3);

public sealed record SubsidioTarifaDto(int Estrato, string CategoriaUso, string Tipo, decimal Porcentaje);

public sealed record TarifaDto(
    int Id, string Nombre, DateOnly VigenteDesde, DateOnly? VigenteHasta, string Estado, decimal TasaInteresMoraMensual,
    IReadOnlyList<CargoFijoDto> CargosFijos, IReadOnlyList<RangoTarifaDto> Rangos, IReadOnlyList<SubsidioTarifaDto> Subsidios);

public sealed record LineaLiquidacionDto(
    string ConceptoCodigo, string ConceptoNombre, string? Rango, decimal Cantidad, decimal ValorUnitario, decimal Valor);

/// <summary>Resultado de "¿cuánto pagaría?"; con Error, las cifras van en cero y la lista vacía.</summary>
public sealed record SimulacionLiquidacionDto(
    IReadOnlyList<LineaLiquidacionDto> Lineas, decimal CargoFijo, decimal Consumo, decimal Subtotal, decimal Subsidio, decimal ValorServicio,
    string? Error = null);

public sealed record ConceptoDto(
    int Id, string Codigo, string Nombre, string? CuentaPuc, bool GeneraInteres, bool EsDelSistema, bool Activo);

public sealed record CategoriaConsumoDto(int? Id, string Nombre, decimal M3Desde, decimal? M3Hasta, string Color, int Orden);
