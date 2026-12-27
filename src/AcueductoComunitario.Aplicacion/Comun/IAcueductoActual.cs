namespace AcueductoComunitario.Aplicacion.Comun;

/// <summary>
/// Primera barrera del aislamiento: resuelve el acueducto de la petición en curso.
/// En Nube viene del subdominio o de la sesión; en Local, de la configuración.
/// </summary>
public interface IAcueductoActual
{
    /// <summary>null solo para el rol Proveedor fuera del contexto de un acueducto.</summary>
    int? AcueductoId { get; }

    bool EsProveedor { get; }

    /// <summary>Fija el acueducto para el resto de la petición o del trabajo en curso.</summary>
    void Fijar(int acueductoId, bool esProveedor = false);
}

/// <summary>Usuario de la petición en curso, para auditoría y permisos.</summary>
public interface IUsuarioActual
{
    string? UsuarioId { get; }
    string? Correo { get; }
    string? Rol { get; }
    bool TienePermiso(string recurso, string accion);
}

/// <summary>Reloj inyectable para que las pruebas controlen el tiempo.</summary>
public interface IReloj
{
    DateTime AhoraUtc { get; }
}

public sealed class RelojSistema : IReloj
{
    public DateTime AhoraUtc => DateTime.UtcNow;
}

/// <summary>Archivos (fotos de medidor, PDF, documentos) detrás de una interfaz: disco local o Azure Blob.</summary>
public interface IAlmacenamiento
{
    Task<string> GuardarAsync(int acueductoId, string carpeta, string nombreArchivo, Stream contenido, CancellationToken ct = default);
    Task<Stream?> AbrirAsync(string ruta, CancellationToken ct = default);
    Task EliminarAsync(string ruta, CancellationToken ct = default);
}
