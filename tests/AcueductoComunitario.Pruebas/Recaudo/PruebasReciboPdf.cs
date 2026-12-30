using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Infraestructura.Recaudo;

namespace AcueductoComunitario.Pruebas.Recaudo;

public sealed class PruebasReciboPdf
{
    [Fact]
    public void El_recibo_es_un_pdf_y_cabe_una_reversion()
    {
        var pago = new PagoDto(12, new DateTime(2027, 3, 10, 14, 0, 0, DateTimeKind.Utc), 50000, 1, "Efectivo", null, "Aplicado", "Oficina",
            5000, null, 3, "cajero", "Pagó dos periodos", 7, "P-001", "Ana Pérez",
            [new PagoAplicacionDto(1, 1, 30000), new PagoAplicacionDto(2, 2, 15000)]);
        var recibo = new ReciboDto("Acueducto Tobía Chica", "900.123.456-7", "Nimaima, Cundinamarca", pago, 0);

        var pdf = new GeneradorPdfReciboQuestPdf().Generar(recibo);
        Assert.True(pdf.Length > 500);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

        var reversion = recibo with { Pago = pago with { Id = 13, Valor = -50000, Estado = "Reversion", ReversaDeId = 12, SaldoAFavor = -5000 } };
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(new GeneradorPdfReciboQuestPdf().Generar(reversion), 0, 4));
    }
}
