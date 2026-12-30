using System.Globalization;
using AcueductoComunitario.Aplicacion.Lecturas;
using ClosedXML.Excel;

namespace AcueductoComunitario.Infraestructura.Archivos;

/// <summary>
/// Lectura y escritura de libros de Excel con ClosedXML (MIT). Las celdas numéricas salen con punto
/// decimal y las fechas como AAAA-MM-DD, independientes de la cultura del servidor: la importación
/// interpreta siempre lo mismo, corra en Windows en español o en Linux en las pruebas.
/// </summary>
public sealed class HojasClosedXml : ILectorDeHojas, IEscritorDeHojas
{
    public IReadOnlyList<IReadOnlyList<string>> LeerPrimeraHoja(byte[] archivo)
    {
        using var flujo = new MemoryStream(archivo);
        using var libro = new XLWorkbook(flujo);
        var hoja = libro.Worksheets.FirstOrDefault() ?? throw new InvalidOperationException("El libro no tiene hojas.");
        var usado = hoja.RangeUsed();
        if (usado is null) return [];

        var filas = new List<IReadOnlyList<string>>();
        var ultimaColumna = usado.LastColumn().ColumnNumber();
        foreach (var fila in usado.Rows())
        {
            var celdas = new string[ultimaColumna];
            for (var c = 1; c <= ultimaColumna; c++)
                celdas[c - 1] = Texto(fila.Cell(c));
            filas.Add(celdas);
        }
        return filas;
    }

    private static string Texto(IXLCell celda)
    {
        if (celda.IsEmpty()) return string.Empty;
        var valor = celda.Value;
        if (valor.IsNumber) return valor.GetNumber().ToString("0.###############", CultureInfo.InvariantCulture);
        if (valor.IsDateTime) return valor.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (valor.IsBoolean) return valor.GetBoolean() ? "1" : "0";
        return celda.GetString().Trim();
    }

    public byte[] Escribir(string nombreHoja, IReadOnlyList<string> encabezados, IReadOnlyList<IReadOnlyList<object?>> filas)
    {
        using var libro = new XLWorkbook();
        var hoja = libro.Worksheets.Add(nombreHoja);

        for (var c = 0; c < encabezados.Count; c++)
        {
            var celda = hoja.Cell(1, c + 1);
            celda.Value = encabezados[c];
            celda.Style.Font.Bold = true;
            celda.Style.Fill.BackgroundColor = XLColor.FromHtml("#E3F2FD");
        }

        for (var f = 0; f < filas.Count; f++)
        {
            var fila = filas[f];
            for (var c = 0; c < fila.Count; c++)
            {
                var celda = hoja.Cell(f + 2, c + 1);
                switch (fila[c])
                {
                    case null: break;
                    case decimal d: celda.Value = d; break;
                    case double d: celda.Value = d; break;
                    case int i: celda.Value = i; break;
                    case long l: celda.Value = l; break;
                    case DateTime dt: celda.Value = dt; celda.Style.DateFormat.Format = "yyyy-MM-dd"; break;
                    case DateOnly dd: celda.Value = dd.ToDateTime(TimeOnly.MinValue); celda.Style.DateFormat.Format = "yyyy-MM-dd"; break;
                    default: celda.Value = fila[c]!.ToString(); break;
                }
            }
        }

        hoja.SheetView.FreezeRows(1);
        hoja.Columns().AdjustToContents();

        using var salida = new MemoryStream();
        libro.SaveAs(salida);
        return salida.ToArray();
    }
}
