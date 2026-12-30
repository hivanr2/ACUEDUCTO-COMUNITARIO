using AcueductoComunitario.Compartido.Contratos;

namespace AcueductoComunitario.Aplicacion.Recaudo;

/// <summary>El recibo de pago impreso. La implementación (QuestPDF) vive en Infraestructura.</summary>
public interface IGeneradorPdfRecibo
{
    byte[] Generar(ReciboDto recibo);
}
