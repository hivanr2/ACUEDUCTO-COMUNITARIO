using System.Globalization;
using AcueductoComunitario.Aplicacion.Recaudo;
using AcueductoComunitario.Compartido.Contratos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AcueductoComunitario.Infraestructura.Recaudo;

/// <summary>
/// Recibo de pago en media carta con QuestPDF (licencia Community: gratis bajo USD 1 millón de ingresos y
/// no para entidades públicas; ver el riesgo en el diseño). Sin dependencias de red ni fuentes externas.
/// </summary>
public sealed class GeneradorPdfReciboQuestPdf : IGeneradorPdfRecibo
{
    // Formato colombiano sin depender de que la máquina tenga los datos de cultura (ICU): $ 25.000
    private static readonly NumberFormatInfo Pesos = new()
    {
        CurrencySymbol = "$ ",
        CurrencyGroupSeparator = ".",
        CurrencyDecimalSeparator = ",",
        CurrencyDecimalDigits = 0,
        CurrencyNegativePattern = 1, // -$ 1.000
        CurrencyPositivePattern = 0
    };

    static GeneradorPdfReciboQuestPdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] Generar(ReciboDto recibo)
    {
        var pago = recibo.Pago;
        var esReversion = pago.Estado == "Reversion";

        return Document.Create(doc =>
        {
            doc.Page(pagina =>
            {
                pagina.Size(PageSizes.A5);
                pagina.Margin(14, Unit.Millimetre);
                pagina.DefaultTextStyle(t => t.FontSize(10));

                pagina.Header().Column(col =>
                {
                    col.Item().Text(recibo.AcueductoNombre).Bold().FontSize(14);
                    if (!string.IsNullOrWhiteSpace(recibo.AcueductoNit)) col.Item().Text($"NIT {recibo.AcueductoNit}");
                    if (!string.IsNullOrWhiteSpace(recibo.AcueductoMunicipio)) col.Item().Text(recibo.AcueductoMunicipio);
                    col.Item().PaddingTop(6).Text(esReversion ? "REVERSIÓN DE PAGO" : "RECIBO DE PAGO").Bold().FontSize(12);
                    col.Item().Text($"N.º {pago.Id}   ·   {pago.FechaUtc:dd/MM/yyyy HH:mm} UTC");
                    col.Item().PaddingVertical(6).LineHorizontal(1);
                });

                pagina.Content().Column(col =>
                {
                    col.Spacing(4);
                    col.Item().Text(t => { t.Span("Predio: ").SemiBold(); t.Span(pago.PredioCodigo); });
                    col.Item().Text(t => { t.Span("Suscriptor: ").SemiBold(); t.Span(pago.Suscriptor); });
                    col.Item().Text(t => { t.Span("Medio de pago: ").SemiBold(); t.Span(pago.Medio); });
                    if (!string.IsNullOrWhiteSpace(pago.Comprobante))
                        col.Item().Text(t => { t.Span("Comprobante: ").SemiBold(); t.Span(pago.Comprobante); });
                    if (pago.ReversaDeId is int original)
                        col.Item().Text(t => { t.Span("Reversa el pago: ").SemiBold(); t.Span($"N.º {original}"); });

                    col.Item().PaddingTop(8).Text("Aplicado a").SemiBold();
                    col.Item().Table(tabla =>
                    {
                        tabla.ColumnsDefinition(c => { c.RelativeColumn(3); c.RelativeColumn(2); });
                        tabla.Header(h =>
                        {
                            h.Cell().BorderBottom(1).Text("Factura").SemiBold();
                            h.Cell().BorderBottom(1).AlignRight().Text("Valor").SemiBold();
                        });
                        foreach (var a in pago.Aplicaciones)
                        {
                            tabla.Cell().Text($"N.º {a.FacturaNumero}");
                            tabla.Cell().AlignRight().Text(a.Valor.ToString("C0", Pesos));
                        }
                        if (pago.SaldoAFavor != 0)
                        {
                            tabla.Cell().Text("Queda a favor del predio");
                            tabla.Cell().AlignRight().Text(pago.SaldoAFavor.ToString("C0", Pesos));
                        }
                        tabla.Cell().BorderTop(1).PaddingTop(2).Text("TOTAL").Bold();
                        tabla.Cell().BorderTop(1).PaddingTop(2).AlignRight().Text(pago.Valor.ToString("C0", Pesos)).Bold();
                    });

                    col.Item().PaddingTop(8).Text(t =>
                    {
                        t.Span("Saldo pendiente del predio después de este pago: ").SemiBold();
                        t.Span(recibo.SaldoRestantePredio.ToString("C0", Pesos));
                    });
                    if (!string.IsNullOrWhiteSpace(pago.Observacion))
                        col.Item().PaddingTop(4).Text($"Observación: {pago.Observacion}").Italic();
                });

                pagina.Footer().AlignCenter().Text(t =>
                {
                    t.Span("Recibido por: ").SemiBold();
                    t.Span(pago.UsuarioId);
                    t.Span("   ·   Acueducto Comunitario");
                });
            });
        }).GeneratePdf();
    }
}
