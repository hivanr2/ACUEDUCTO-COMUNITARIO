using System.Globalization;
using System.Text;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.Lecturas;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Facturacion;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Facturacion;

/// <summary>
/// La puerta de salida de la fase 1: la facturación de un periodo comparada, predio por predio, con la
/// planilla de Excel con la que el acueducto venía facturando. Es lo que dice que el sistema reemplaza
/// a la hoja sin cambiar un peso. Portado del concepto de ACUEDUCTO, generalizado a cualquier hoja:
/// se reconocen las columnas por su encabezado (sin tildes, mayúsculas ni espacios) y solo se comparan
/// las que la hoja traiga.
/// </summary>
public sealed record AuditarContraExcel(int PeriodoId, byte[] Archivo, decimal Tolerancia = 1m) : IConsulta<AuditoriaExcelDto>;

public sealed class AuditarContraExcelManejador(IUnidadDeTrabajo udt, ILectorDeHojas lector)
    : IManejadorConsulta<AuditarContraExcel, AuditoriaExcelDto>
{
    /// <summary>Qué columna de la hoja corresponde a qué cifra de la factura. Los nombres van normalizados.</summary>
    private static readonly (string Campo, string[] Nombres)[] Columnas =
    [
        ("LecturaAnterior", ["lecturaanterior", "anterior", "lectant"]),
        ("LecturaActual", ["lecturaactual", "lectura", "actual", "lectact"]),
        ("Consumo", ["consumo", "consumom3", "m3", "metros"]),
        ("CargoFijo", ["cargofijo", "fijo", "cargo"]),
        ("Consumo$", ["valorconsumo", "vrconsumo", "consumovalor", "valorm3"]),
        ("Subsidio", ["subsidio", "subsidiocontribucion", "contribucion"]),
        ("SaldoAnterior", ["saldoanterior", "saldoant", "deuda", "mora"]),
        ("Interes", ["interes", "intereses", "interesmora"]),
        ("Total", ["total", "totalfactura", "totalapagar", "valortotal", "neto"]),
    ];

    public async Task<AuditoriaExcelDto> ManejarAsync(AuditarContraExcel consulta, CancellationToken ct)
    {
        var filas = lector.LeerPrimeraHoja(consulta.Archivo);
        if (filas.Count < 2)
            return AuditoriaExcelDto.Error("La hoja no tiene filas de datos debajo del encabezado.");

        var encabezados = filas[0].Select(Normalizar).ToList();
        var colCodigo = encabezados.FindIndex(e => e is "codigo" or "predio" or "codigopredio" or "cod");
        if (colCodigo < 0)
            return AuditoriaExcelDto.Error("La hoja necesita una columna «Codigo» con el código del predio.");

        var columnas = Columnas
            .Select(c => (c.Campo, Indice: encabezados.FindIndex(e => c.Nombres.Contains(e))))
            .Where(c => c.Indice >= 0)
            .ToList();
        if (columnas.Count == 0)
            return AuditoriaExcelDto.Error("La hoja no trae ninguna columna comparable (Consumo, CargoFijo, Subsidio, SaldoAnterior, Interes, Total…).");

        var facturas = await udt.Facturas.Include(f => f.Detalles)
            .Where(f => f.PeriodoId == consulta.PeriodoId && f.Estado != EstadoFactura.Anulada)
            .ToListAsync(ct);
        var porCodigo = facturas.ToDictionary(f => f.PredioCodigo.Trim().ToUpperInvariant());

        var diferencias = new List<DiferenciaExcelDto>();
        var sinFactura = new List<string>();
        var vistos = new HashSet<string>();
        int comparados = 0, conDiferencias = 0;
        var totalHoja = 0m;
        var totalSistema = 0m;

        foreach (var fila in filas.Skip(1))
        {
            var codigo = Celda(fila, colCodigo)?.ToUpperInvariant();
            if (codigo is null) continue;
            vistos.Add(codigo);

            if (!porCodigo.TryGetValue(codigo, out var factura))
            {
                sinFactura.Add(codigo);
                continue;
            }

            comparados++;
            var hayDiferencia = false;
            foreach (var (campo, indice) in columnas)
            {
                var texto = Celda(fila, indice);
                if (texto is null || !ImportarLecturasExcelManejador.TryNumero(texto, out var valorHoja)) continue;
                var valorSistema = ValorDe(factura, campo);
                if (campo == "Total") { totalHoja += valorHoja; totalSistema += valorSistema; }
                // La tolerancia es en pesos y absorbe redondeos; en metros cúbicos no hay redondeo que absorber.
                var tolerancia = EsVolumen(campo) ? 0.0005m : consulta.Tolerancia;
                if (Math.Abs(valorHoja - valorSistema) <= tolerancia) continue;

                hayDiferencia = true;
                diferencias.Add(new DiferenciaExcelDto(codigo, factura.Numero, campo, valorHoja, valorSistema, valorSistema - valorHoja));
            }
            if (hayDiferencia) conDiferencias++;
        }

        var sinFila = porCodigo.Keys.Where(c => !vistos.Contains(c)).OrderBy(c => c).ToList();

        return new AuditoriaExcelDto(
            consulta.PeriodoId, comparados, conDiferencias, columnas.Select(c => c.Campo).ToList(),
            diferencias.OrderBy(d => d.PredioCodigo).ThenBy(d => d.Campo).ToList(),
            sinFactura.OrderBy(c => c).ToList(), sinFila, totalHoja, totalSistema);
    }

    /// <summary>La cifra de la factura que corresponde a cada columna. El subsidio se compara en valor absoluto: la hoja suele traerlo positivo.</summary>
    private static decimal ValorDe(Factura f, string campo) => campo switch
    {
        "LecturaAnterior" => f.LecturaAnterior,
        "LecturaActual" => f.LecturaActual,
        "Consumo" => f.ConsumoM3,
        "CargoFijo" => f.Detalles.Where(d => d.ConceptoCodigo == Dominio.Tarifas.Concepto.Codigos.CargoFijo).Sum(d => d.Valor),
        "Consumo$" => f.Detalles.Where(d => d.Rango != null).Sum(d => d.Valor),
        "Subsidio" => Math.Abs(f.Subsidio),
        "SaldoAnterior" => f.SaldoAnterior,
        "Interes" => f.Interes,
        "Total" => f.Total,
        _ => 0
    };

    private static bool EsVolumen(string campo) => campo is "LecturaAnterior" or "LecturaActual" or "Consumo";

    private static string? Celda(IReadOnlyList<string> fila, int indice) =>
        indice >= 0 && indice < fila.Count && !string.IsNullOrWhiteSpace(fila[indice]) ? fila[indice].Trim() : null;

    private static string Normalizar(string s)
    {
        var sinTildes = s.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        return new string(sinTildes.ToArray()).ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("$", "").Replace(".", "");
    }
}
