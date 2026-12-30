using System.Security.Cryptography;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Facturacion;

/// <summary>Dibuja el PDF de una factura. La implementación (QuestPDF) vive en Infraestructura.</summary>
public interface IGeneradorPdfFactura
{
    byte[] Generar(FacturaPdfDto factura);
}

/// <summary>Resultado de pedir el PDF: los bytes y el nombre del archivo, o el motivo por el que no está.</summary>
public sealed record ArchivoPdfDto(bool Exito, string? Mensaje, byte[]? Contenido, string? NombreArchivo, string? Hash)
{
    public static ArchivoPdfDto Error(string mensaje) => new(false, mensaje, null, null, null);
}

/// <summary>
/// El PDF de la factura se genera UNA vez: se guarda en el almacenamiento y su SHA-256 queda en la
/// factura. Pedirlo de nuevo devuelve el archivo guardado; si el archivo no está (un restore de la base
/// sin la carpeta de archivos), se dice con esas palabras en vez de generar un documento distinto del
/// emitido.
/// </summary>
public sealed record GenerarPdfFactura(int FacturaId) : IComando<ArchivoPdfDto>;

public sealed class GenerarPdfFacturaManejador(
    IUnidadDeTrabajo udt, IAcueductoActual actual, IMediador mediador, IGeneradorPdfFactura generador, IAlmacenamiento almacenamiento)
    : IManejadorComando<GenerarPdfFactura, ArchivoPdfDto>
{
    public async Task<ArchivoPdfDto> ManejarAsync(GenerarPdfFactura comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId)
            return ArchivoPdfDto.Error("No hay un acueducto en contexto.");

        var factura = await udt.Facturas.FirstOrDefaultAsync(f => f.Id == comando.FacturaId, ct);
        if (factura is null) return ArchivoPdfDto.Error("La factura no existe.");
        var nombre = $"factura-{factura.Numero}.pdf";

        if (factura.HashPdf is not null && factura.RutaPdf is not null)
        {
            await using var guardado = await almacenamiento.AbrirAsync(factura.RutaPdf, ct);
            if (guardado is null)
                return ArchivoPdfDto.Error($"El PDF de la factura {factura.Numero} fue emitido pero el archivo no está en el disco del servidor.");
            using var memoria = new MemoryStream();
            await guardado.CopyToAsync(memoria, ct);
            return new ArchivoPdfDto(true, null, memoria.ToArray(), nombre, factura.HashPdf);
        }

        var dto = await mediador.ConsultarAsync(new ObtenerFactura(factura.Id), ct);
        if (dto is null) return ArchivoPdfDto.Error("La factura no existe.");
        var acueducto = await udt.Acueductos.Where(a => a.Id == acueductoId)
            .Select(a => new AcueductoEnFacturaDto(a.Nombre, a.Nit, a.Municipio, a.Departamento, a.CuentaBancariaQr))
            .FirstAsync(ct);

        var bytes = generador.Generar(new FacturaPdfDto(dto, acueducto));
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        using var contenido = new MemoryStream(bytes);
        var ruta = await almacenamiento.GuardarAsync(acueductoId, $"facturas-{factura.PeriodoId}", nombre, contenido, ct);

        factura.HashPdf = hash;
        factura.RutaPdf = ruta;
        await udt.GuardarAsync(ct);

        return new ArchivoPdfDto(true, null, bytes, nombre, hash);
    }
}
