namespace AcueductoComunitario.Compartido;

/// <summary>El mismo binario corre en dos modos fijados por configuración.</summary>
public enum ModoOperacion
{
    /// <summary>Muchos acueductos en una base compartida; el acueducto se resuelve por subdominio o sesión.</summary>
    Nube = 1,

    /// <summary>Un solo acueducto en el servidor de la organización; AcueductoId fijo en appsettings.</summary>
    Local = 2
}

/// <summary>Sección "AcueductoComunitario" de appsettings.</summary>
public sealed class OpcionesSistema
{
    public const string Seccion = "AcueductoComunitario";

    public ModoOperacion Modo { get; set; } = ModoOperacion.Local;

    /// <summary>Solo en modo Local: el único acueducto de esta instalación.</summary>
    public int? AcueductoLocalId { get; set; }

    /// <summary>Solo en modo Nube: dominio base para resolver el acueducto por subdominio (sitio.co).</summary>
    public string? DominioBase { get; set; }

    /// <summary>Carpeta de archivos (fotos, PDF, documentos) cuando el almacenamiento es en disco.</summary>
    public string RutaArchivos { get; set; } = "archivos";
}
