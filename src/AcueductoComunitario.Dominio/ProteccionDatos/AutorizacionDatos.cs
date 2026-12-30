using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.ProteccionDatos;

public enum TipoAutorizacion
{
    Firmada = 1,
    Verbal = 2
}

/// <summary>
/// Autorización de tratamiento de datos personales (Ley 1581 de 2012) de un suscriptor
/// o predio. Sin autorización registrada, el sistema avisa en cada factura emitida.
/// </summary>
public class AutorizacionDatos : EntidadDeAcueducto
{
    /// <summary>Tipo y número de documento del titular.</summary>
    public string DocumentoTitular { get; set; } = string.Empty;

    /// <summary>Predio al que aplica, si se registró para uno; null para una autorización general del titular.</summary>
    public int? PredioId { get; set; }
    public string NombreTitular { get; set; } = string.Empty;

    public TipoAutorizacion Tipo { get; set; }
    public DateOnly Fecha { get; set; }

    /// <summary>Ruta en IAlmacenamiento de la firma escaneada o del audio de la autorización verbal.</summary>
    public string? RutaEvidencia { get; set; }

    /// <summary>Versión de la política de tratamiento aceptada.</summary>
    public string VersionPolitica { get; set; } = string.Empty;

    /// <summary>Fecha en que el titular pidió supresión; el suscriptor se anonimiza y la contabilidad se conserva.</summary>
    public DateOnly? SupresionSolicitada { get; set; }

    public bool Vigente => SupresionSolicitada is null;

    public static AutorizacionDatos Registrar(
        int acueductoId, string documento, string nombre, TipoAutorizacion tipo, DateOnly fecha,
        string versionPolitica, string? rutaEvidencia)
    {
        if (string.IsNullOrWhiteSpace(documento))
            throw new ExcepcionDominio("La autorización necesita el documento del titular.");
        if (tipo == TipoAutorizacion.Verbal && string.IsNullOrWhiteSpace(rutaEvidencia))
            throw new ExcepcionDominio("Una autorización verbal necesita evidencia (audio o acta).");
        if (string.IsNullOrWhiteSpace(versionPolitica))
            throw new ExcepcionDominio("La autorización debe indicar la versión de la política aceptada.");

        return new AutorizacionDatos
        {
            AcueductoId = acueductoId,
            DocumentoTitular = documento.Trim(),
            NombreTitular = nombre.Trim(),
            Tipo = tipo,
            Fecha = fecha,
            VersionPolitica = versionPolitica,
            RutaEvidencia = rutaEvidencia
        };
    }
}

/// <summary>Política de tratamiento publicada en el portal; cada versión queda registrada.</summary>
public class PoliticaTratamiento : EntidadDeAcueducto
{
    public string VersionPolitica { get; set; } = string.Empty;
    public DateOnly VigenteDesde { get; set; }
    public string Texto { get; set; } = string.Empty;
}
