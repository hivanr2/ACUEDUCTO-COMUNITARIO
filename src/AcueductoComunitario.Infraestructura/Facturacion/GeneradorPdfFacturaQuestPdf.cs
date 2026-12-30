using System.Globalization;
using AcueductoComunitario.Aplicacion.Facturacion;
using AcueductoComunitario.Compartido.Contratos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ZXing;
using ZXing.Common;
using ZXing.Rendering;

namespace AcueductoComunitario.Infraestructura.Facturacion;

/// <summary>
/// La factura en PDF con QuestPDF (licencia Community: gratis bajo USD 1 millón de ingresos y no para
/// entidades públicas; la alternativa, si un cliente lo exige, es PdfSharpCore detrás de esta misma
/// interfaz). El código de barras Code128 y el QR de pago salen de ZXing.Net (Apache-2.0) como SVG,
/// que QuestPDF dibuja directo: sin biblioteca de imágenes de por medio.
/// </summary>
public sealed class GeneradorPdfFacturaQuestPdf : IGeneradorPdfFactura
{
    private static readonly CultureInfo Co = CultureInfo.GetCultureInfo("es-CO");

    static GeneradorPdfFacturaQuestPdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] Generar(FacturaPdfDto datos)
    {
        var f = datos.Factura;
        var a = datos.Acueducto;
        var codigoBarras = Svg(BarcodeFormat.CODE_128, f.Numero.ToString(CultureInfo.InvariantCulture), 320, 60);
        var qr = Svg(BarcodeFormat.QR_CODE, TextoDePago(a, f), 140, 140);

        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.Letter);
                pagina.Margin(1.5f, Unit.Centimetre);
                pagina.DefaultTextStyle(x => x.FontSize(9));

                pagina.Header().Element(c => Encabezado(c, a, f));
                pagina.Content().Element(c => Cuerpo(c, f, codigoBarras, qr));
                pagina.Footer().AlignCenter().Text(t =>
                {
                    t.Span("Factura ").FontSize(7);
                    t.Span(f.Numero.ToString(CultureInfo.InvariantCulture)).FontSize(7).SemiBold();
                    t.Span(" · Página ").FontSize(7);
                    t.CurrentPageNumber().FontSize(7);
                });
            });
        });

        return documento.GeneratePdf();
    }

    private static void Encabezado(IContainer c, AcueductoEnFacturaDto a, FacturaDto f)
    {
        c.Row(fila =>
        {
            fila.RelativeItem().Column(col =>
            {
                col.Item().Text(a.Nombre).FontSize(14).Bold();
                if (!string.IsNullOrWhiteSpace(a.Nit)) col.Item().Text($"NIT {a.Nit}");
                var lugar = string.Join(", ", new[] { a.Municipio, a.Departamento }.Where(x => !string.IsNullOrWhiteSpace(x)));
                if (lugar.Length > 0) col.Item().Text(lugar);
                col.Item().Text("Factura de servicio de acueducto").FontSize(10).SemiBold();
            });
            fila.ConstantItem(200).Column(col =>
            {
                col.Item().AlignRight().Text($"Factura N.° {f.Numero}").FontSize(13).Bold();
                col.Item().AlignRight().Text($"Periodo {f.Periodo}: {f.PeriodoInicio:dd/MM/yyyy} a {f.PeriodoFin:dd/MM/yyyy}");
                col.Item().AlignRight().Text($"Emitida el {f.EmisionUtc.ToLocalTime():dd/MM/yyyy}");
                col.Item().AlignRight().Text($"Pago oportuno: {f.Vencimiento:dd/MM/yyyy}").SemiBold();
                col.Item().AlignRight().Text($"Suspensión desde: {f.Suspension:dd/MM/yyyy}");
            });
        });
    }

    private static void Cuerpo(IContainer c, FacturaDto f, string codigoBarras, string qr)
    {
        c.PaddingTop(10).Column(col =>
        {
            col.Spacing(8);

            // Predio y suscriptor
            col.Item().Border(0.5f).Padding(6).Row(fila =>
            {
                fila.RelativeItem().Column(x =>
                {
                    x.Item().Text(t => { t.Span("Suscriptor: ").SemiBold(); t.Span(f.SuscriptorNombre); });
                    x.Item().Text(t => { t.Span("Predio: ").SemiBold(); t.Span(f.PredioCodigo); });
                    x.Item().Text(t => { t.Span("Dirección: ").SemiBold(); t.Span(f.Direccion); });
                });
                fila.RelativeItem().Column(x =>
                {
                    x.Item().Text(t => { t.Span("Estrato: ").SemiBold(); t.Span(f.Estrato.ToString(CultureInfo.InvariantCulture)); });
                    x.Item().Text(t => { t.Span("Lectura anterior: ").SemiBold(); t.Span(Volumen(f.LecturaAnterior)); });
                    x.Item().Text(t => { t.Span("Lectura actual: ").SemiBold(); t.Span(Volumen(f.LecturaActual)); });
                    x.Item().Text(t => { t.Span("Consumo: ").SemiBold(); t.Span($"{Volumen(f.ConsumoM3)} m³"); });
                });
            });

            // Detalle
            col.Item().Table(tabla =>
            {
                tabla.ColumnsDefinition(cd =>
                {
                    cd.RelativeColumn(4);
                    cd.RelativeColumn(1.5f);
                    cd.RelativeColumn(1.5f);
                    cd.RelativeColumn(2);
                });
                tabla.Header(h =>
                {
                    h.Cell().Element(Celda).Text("Concepto").SemiBold();
                    h.Cell().Element(Celda).AlignRight().Text("Cantidad").SemiBold();
                    h.Cell().Element(Celda).AlignRight().Text("Valor unitario").SemiBold();
                    h.Cell().Element(Celda).AlignRight().Text("Valor").SemiBold();
                });
                foreach (var d in f.Detalles)
                {
                    tabla.Cell().Element(Celda).Text(d.ConceptoNombre);
                    tabla.Cell().Element(Celda).AlignRight().Text(Volumen(d.Cantidad));
                    tabla.Cell().Element(Celda).AlignRight().Text(Dinero(d.ValorUnitario));
                    tabla.Cell().Element(Celda).AlignRight().Text(Dinero(d.Valor));
                }
            });

            // Totales
            col.Item().AlignRight().Width(260).Column(x =>
            {
                Fila(x, "Servicio del periodo", f.Subtotal);
                Fila(x, f.Subsidio < 0 ? "Subsidio" : "Contribución", f.Subsidio, f.Subsidio != 0);
                Fila(x, "Saldo anterior", f.SaldoAnterior, f.SaldoAnterior != 0);
                Fila(x, "Interés de mora", f.Interes, f.Interes != 0);
                Fila(x, "Otros conceptos", f.Otros, f.Otros != 0);
                x.Item().BorderTop(1).PaddingTop(3).Row(r =>
                {
                    r.RelativeItem().Text("TOTAL A PAGAR").Bold().FontSize(12);
                    r.ConstantItem(110).AlignRight().Text(Dinero(f.Total)).Bold().FontSize(12);
                });
                if (f.Saldo != f.Total)
                    Fila(x, "Saldo pendiente", f.Saldo);
            });

            if (f.SinAutorizacionDatos)
                col.Item().Background(Colors.Amber.Lighten4).Padding(5).Text(
                    "El acueducto no tiene registrada su autorización para el tratamiento de datos personales (Ley 1581 de 2012). " +
                    "Acérquese a la oficina para firmarla o darla verbalmente.").FontSize(8);

            // Pago: QR y código de barras
            col.Item().PaddingTop(6).Row(fila =>
            {
                fila.ConstantItem(140).Column(x =>
                {
                    x.Item().Svg(qr);
                    x.Item().AlignCenter().Text("Escanee para pagar").FontSize(7);
                });
                fila.RelativeItem().PaddingLeft(12).Column(x =>
                {
                    x.Item().Text("Pague antes de la fecha de pago oportuno para evitar interés de mora y suspensión del servicio.").FontSize(8);
                    x.Item().PaddingTop(6).Width(320).Svg(codigoBarras);
                    x.Item().Text(f.Numero.ToString(CultureInfo.InvariantCulture)).FontSize(8).AlignCenter();
                });
            });
        });
    }

    private static void Fila(ColumnDescriptor x, string etiqueta, decimal valor, bool mostrar = true)
    {
        if (!mostrar) return;
        x.Item().Row(r =>
        {
            r.RelativeItem().Text(etiqueta);
            r.ConstantItem(110).AlignRight().Text(Dinero(valor));
        });
    }

    private static IContainer Celda(IContainer c) =>
        c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingHorizontal(2);

    private static string Dinero(decimal v) => v.ToString("C0", Co);
    private static string Volumen(decimal v) => v.ToString("0.###", Co);

    /// <summary>Texto del QR: los datos bancarios del acueducto, la factura y el valor, para que el pagador lo tenga a mano.</summary>
    public static string TextoDePago(AcueductoEnFacturaDto a, FacturaDto f) =>
        $"ACUEDUCTO:{a.Nombre}|CUENTA:{a.CuentaBancariaQr ?? "no registrada"}|FACTURA:{f.Numero}|PREDIO:{f.PredioCodigo}|VALOR:{f.Total:0}|VENCE:{f.Vencimiento:yyyy-MM-dd}";

    private static string Svg(BarcodeFormat formato, string contenido, int ancho, int alto)
    {
        var escritor = new BarcodeWriterSvg
        {
            Format = formato,
            Options = new EncodingOptions { Width = ancho, Height = alto, Margin = formato == BarcodeFormat.QR_CODE ? 1 : 4, PureBarcode = true }
        };
        return escritor.Write(contenido).Content;
    }
}
