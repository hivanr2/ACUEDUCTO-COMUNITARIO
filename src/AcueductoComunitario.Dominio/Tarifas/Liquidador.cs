using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;

namespace AcueductoComunitario.Dominio.Tarifas;

/// <summary>Una línea de la liquidación, lista para volverse FacturaDetalle.</summary>
public sealed record LineaLiquidada(
    string ConceptoCodigo, string ConceptoNombre, TipoRango? Rango, decimal Cantidad, decimal ValorUnitario, decimal Valor);

/// <summary>Resultado de liquidar el servicio de un periodo. Subsidio es negativo; la contribución, positiva.</summary>
public sealed record Liquidacion(
    IReadOnlyList<LineaLiquidada> Lineas,
    decimal CargoFijo,
    decimal Consumo,
    decimal Subtotal,
    decimal Subsidio,
    TarifaAplicada TarifaAplicada)
{
    /// <summary>Lo que el suscriptor paga por el servicio del periodo: cargo fijo + consumo ± subsidio.</summary>
    public decimal ValorServicio => Subtotal + Subsidio;
}

/// <summary>
/// La copia de la tarifa que queda congelada en la factura (TarifaAplicadaJson). Ya viene escalada a
/// los meses del periodo: así la factura se explica sola sin volver a la tarifa.
/// </summary>
public sealed record TarifaAplicada(
    int TarifaId,
    string Nombre,
    DateOnly VigenteDesde,
    int Meses,
    int Estrato,
    CategoriaUso CategoriaUso,
    decimal CargoFijoPeriodo,
    IReadOnlyList<RangoAplicado> Rangos,
    TipoAjusteTarifa? Ajuste,
    decimal PorcentajeAjuste,
    decimal TasaInteresMoraMensual);

public sealed record RangoAplicado(TipoRango Tipo, decimal M3Desde, decimal? M3Hasta, decimal ValorM3);

/// <summary>
/// El motor de liquidación. Puro: recibe la tarifa y los datos del predio y devuelve las líneas.
/// La tarifa se declara por mes; aquí se escala a los meses del periodo (2 si es bimestral):
/// el cargo fijo se multiplica y los límites de los rangos también (16 m³/mes son 32 m³ en el bimestre).
///
/// Subsidio: aplica al cargo fijo y al consumo básico (Ley 142 de 1994, art. 99). Contribución: aplica a
/// todo el servicio. Los valores se redondean a pesos (2 decimales) línea por línea, que es como se
/// imprimen; el total es la suma de lo impreso.
/// </summary>
public static class Liquidador
{
    public static Liquidacion Liquidar(Tarifa tarifa, int estrato, CategoriaUso categoria, decimal consumoM3, int meses)
    {
        if (meses <= 0) throw new ExcepcionDominio("El periodo debe cubrir al menos un mes.");
        if (consumoM3 < 0) throw new ExcepcionDominio("El consumo no puede ser negativo.");
        Tarifa.ValidarRangos(tarifa.Rangos);

        var lineas = new List<LineaLiquidada>();

        // 1. Cargo fijo: el del estrato y la categoría; si la categoría no distingue estrato, el de estrato 0.
        var cargo = tarifa.CargosFijos.FirstOrDefault(c => c.CategoriaUso == categoria && c.Estrato == estrato)
                    ?? tarifa.CargosFijos.FirstOrDefault(c => c.CategoriaUso == categoria && c.Estrato == 0)
                    ?? throw new ExcepcionDominio($"La tarifa «{tarifa.Nombre}» no tiene cargo fijo para {categoria} estrato {estrato}.");
        var cargoFijo = Redondear(cargo.Valor * meses);
        lineas.Add(new LineaLiquidada(Concepto.Codigos.CargoFijo, "Cargo fijo", null, meses, cargo.Valor, cargoFijo));

        // 2. Consumo por rangos, con los límites escalados a los meses del periodo.
        var rangos = tarifa.Rangos.OrderBy(r => r.M3Desde)
            .Select(r => new RangoAplicado(r.Tipo, r.M3Desde * meses, r.M3Hasta * meses, r.ValorM3))
            .ToList();

        decimal consumo = 0, consumoBasico = 0;
        foreach (var rango in rangos)
        {
            var tope = rango.M3Hasta ?? decimal.MaxValue;
            var m3 = Math.Max(0, Math.Min(consumoM3, tope) - rango.M3Desde);
            if (m3 <= 0) continue;

            var valor = Redondear(m3 * rango.ValorM3);
            consumo += valor;
            if (rango.Tipo == TipoRango.Basico) consumoBasico += valor;
            lineas.Add(new LineaLiquidada(CodigoDeRango(rango.Tipo), NombreDeRango(rango.Tipo), rango.Tipo, m3, rango.ValorM3, valor));
        }

        var subtotal = cargoFijo + consumo;

        // 3. Subsidio o contribución del estrato y la categoría.
        var ajuste = tarifa.Subsidios.FirstOrDefault(s => s.CategoriaUso == categoria && s.Estrato == estrato)
                     ?? tarifa.Subsidios.FirstOrDefault(s => s.CategoriaUso == categoria && s.Estrato == 0);
        decimal subsidio = 0;
        if (ajuste is not null && ajuste.Porcentaje > 0)
        {
            if (ajuste.Tipo == TipoAjusteTarifa.Subsidio)
            {
                subsidio = -Redondear((cargoFijo + consumoBasico) * ajuste.Porcentaje);
                lineas.Add(new LineaLiquidada(Concepto.Codigos.Subsidio, $"Subsidio {ajuste.Porcentaje:P0}", null, 1, subsidio, subsidio));
            }
            else
            {
                subsidio = Redondear(subtotal * ajuste.Porcentaje);
                lineas.Add(new LineaLiquidada(Concepto.Codigos.Contribucion, $"Contribución {ajuste.Porcentaje:P0}", null, 1, subsidio, subsidio));
            }
        }

        var aplicada = new TarifaAplicada(
            tarifa.Id, tarifa.Nombre, tarifa.VigenteDesde, meses, estrato, categoria, cargoFijo, rangos,
            ajuste?.Tipo, ajuste?.Porcentaje ?? 0, tarifa.TasaInteresMoraMensual);

        return new Liquidacion(lineas, cargoFijo, consumo, subtotal, subsidio, aplicada);
    }

    /// <summary>Interés simple de mora sobre un saldo vencido: saldo × tasa mensual × meses, a pesos.</summary>
    public static decimal InteresMora(decimal saldoVencido, decimal tasaMensual, int meses)
    {
        if (saldoVencido <= 0 || tasaMensual <= 0 || meses <= 0) return 0;
        return Redondear(saldoVencido * tasaMensual * meses);
    }

    public static decimal Redondear(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    public static string CodigoDeRango(TipoRango tipo) => tipo switch
    {
        TipoRango.Basico => Concepto.Codigos.ConsumoBasico,
        TipoRango.Complementario => Concepto.Codigos.ConsumoComplementario,
        _ => Concepto.Codigos.ConsumoSuntuario
    };

    public static string NombreDeRango(TipoRango tipo) => tipo switch
    {
        TipoRango.Basico => "Consumo básico",
        TipoRango.Complementario => "Consumo complementario",
        _ => "Consumo suntuario"
    };
}
