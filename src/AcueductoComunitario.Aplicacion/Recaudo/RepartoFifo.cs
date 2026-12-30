namespace AcueductoComunitario.Aplicacion.Recaudo;

/// <summary>Una factura con saldo, en el orden en que se abona.</summary>
public sealed record FacturaConSaldo(int FacturaId, long Numero, decimal Saldo);

/// <summary>Cuánto le tocó a cada factura.</summary>
public sealed record Abono(int FacturaId, long Numero, decimal Valor);

/// <summary>
/// La regla de recaudo, pura: un valor se aplica a las facturas de la más antigua a la más reciente
/// hasta agotarse; lo que sobra queda a favor del predio. Las facturas llegan YA ordenadas
/// (vencimiento, número): quien ordena es quien consulta.
/// </summary>
public static class RepartoFifo
{
    public static (IReadOnlyList<Abono> Abonos, decimal Sobrante) Repartir(decimal valor, IEnumerable<FacturaConSaldo> facturas)
    {
        if (valor < 0) throw new ArgumentOutOfRangeException(nameof(valor), "El valor a repartir no puede ser negativo.");

        var abonos = new List<Abono>();
        var restante = valor;
        foreach (var f in facturas)
        {
            if (restante <= 0) break;
            if (f.Saldo <= 0) continue;
            var abono = Math.Min(restante, f.Saldo);
            abonos.Add(new Abono(f.FacturaId, f.Numero, abono));
            restante -= abono;
        }
        return (abonos, restante);
    }
}
