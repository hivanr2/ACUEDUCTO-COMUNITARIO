using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Suscriptores;

public enum TipoDocumento
{
    CedulaCiudadania = 1,
    CedulaExtranjeria = 2,
    Nit = 3,
    Pasaporte = 4,
    TarjetaIdentidad = 5,
    Otro = 9
}

/// <summary>
/// La persona (natural o jurídica) responsable de uno o varios predios. El documento es único
/// por acueducto. La supresión (Ley 1581) anonimiza esta entidad y conserva la contabilidad.
/// </summary>
public class Suscriptor : EntidadDeAcueducto
{
    public TipoDocumento TipoDocumento { get; set; } = TipoDocumento.CedulaCiudadania;
    public string NumeroDocumento { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string? Telefono { get; set; }
    public string? Correo { get; set; }
    public string? Direccion { get; set; }
    public bool Activo { get; set; } = true;

    /// <summary>Fecha en que se anonimizó por una solicitud de supresión; null si sigue identificado.</summary>
    public DateTime? AnonimizadoUtc { get; set; }

    public static Suscriptor Crear(int acueductoId, TipoDocumento tipo, string numeroDocumento, string nombre,
        string? telefono = null, string? correo = null, string? direccion = null)
    {
        if (string.IsNullOrWhiteSpace(numeroDocumento))
            throw new ExcepcionDominio("El suscriptor necesita número de documento.");
        if (string.IsNullOrWhiteSpace(nombre))
            throw new ExcepcionDominio("El suscriptor necesita nombre.");

        return new Suscriptor
        {
            AcueductoId = acueductoId,
            TipoDocumento = tipo,
            NumeroDocumento = numeroDocumento.Trim(),
            Nombre = nombre.Trim(),
            Telefono = Limpiar(telefono),
            Correo = Limpiar(correo)?.ToLowerInvariant(),
            Direccion = Limpiar(direccion)
        };
    }

    /// <summary>Derecho de supresión: se borra lo que identifica a la persona y se conserva la fila para la contabilidad.</summary>
    public void Anonimizar(DateTime ahoraUtc)
    {
        Nombre = "SUPRIMIDO";
        NumeroDocumento = "SUPRIMIDO-" + Id;
        Telefono = null;
        Correo = null;
        Direccion = null;
        Activo = false;
        AnonimizadoUtc = ahoraUtc;
    }

    internal static string? Limpiar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
