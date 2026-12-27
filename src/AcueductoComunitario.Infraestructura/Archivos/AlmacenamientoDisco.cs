using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido;
using Microsoft.Extensions.Options;

namespace AcueductoComunitario.Infraestructura.Archivos;

/// <summary>
/// Archivos en una carpeta del servidor, con prefijo por acueducto. Nunca en la base de datos:
/// SQL Server Express limita cada base a 10 GB. Azure Blob es la otra implementación posible.
/// </summary>
public sealed class AlmacenamientoDisco(IOptions<OpcionesSistema> opciones) : IAlmacenamiento
{
    private readonly string _raiz = Path.GetFullPath(opciones.Value.RutaArchivos);

    public async Task<string> GuardarAsync(int acueductoId, string carpeta, string nombreArchivo, Stream contenido, CancellationToken ct = default)
    {
        var nombreSeguro = Path.GetFileName(nombreArchivo);
        var relativa = Path.Combine(acueductoId.ToString(), Sanear(carpeta), $"{Guid.NewGuid():N}_{nombreSeguro}");
        var completa = RutaCompleta(relativa);
        Directory.CreateDirectory(Path.GetDirectoryName(completa)!);
        await using var destino = File.Create(completa);
        await contenido.CopyToAsync(destino, ct);
        return relativa.Replace('\\', '/');
    }

    public Task<Stream?> AbrirAsync(string ruta, CancellationToken ct = default)
    {
        var completa = RutaCompleta(ruta);
        return Task.FromResult<Stream?>(File.Exists(completa) ? File.OpenRead(completa) : null);
    }

    public Task EliminarAsync(string ruta, CancellationToken ct = default)
    {
        var completa = RutaCompleta(ruta);
        if (File.Exists(completa)) File.Delete(completa);
        return Task.CompletedTask;
    }

    private string RutaCompleta(string relativa)
    {
        var completa = Path.GetFullPath(Path.Combine(_raiz, relativa));
        if (!completa.StartsWith(_raiz, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Ruta fuera de la carpeta de archivos.");
        return completa;
    }

    private static string Sanear(string carpeta) =>
        new(carpeta.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray());
}
