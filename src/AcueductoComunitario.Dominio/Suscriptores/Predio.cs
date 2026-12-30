using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Suscriptores;

/// <summary>Categoría de uso del servicio; decide cargo fijo y subsidio junto con el estrato.</summary>
public enum CategoriaUso
{
    Residencial = 1,
    Comercial = 2,
    Oficial = 3,
    Industrial = 4,
    Especial = 5
}

public enum EstadoPredio
{
    Activo = 1,
    Suspendido = 2,
    Retirado = 3
}

/// <summary>
/// El punto de servicio: a lo sumo un medidor activo (ver <see cref="PredioMedidor"/>), un suscriptor
/// responsable, y su lugar en la ruta de lectura. El código es único por acueducto y es con el que
/// el suscriptor consulta en el portal.
/// </summary>
public class Predio : EntidadDeAcueducto
{
    public string Codigo { get; set; } = string.Empty;
    public int SuscriptorId { get; set; }
    public string Direccion { get; set; } = string.Empty;

    /// <summary>Sector o vereda.</summary>
    public string? Sector { get; set; }

    /// <summary>Estrato socioeconómico 1 a 6; 0 cuando no aplica (oficial, industrial).</summary>
    public int Estrato { get; set; } = 1;
    public CategoriaUso CategoriaUso { get; set; } = CategoriaUso.Residencial;

    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }

    public EstadoPredio Estado { get; set; } = EstadoPredio.Activo;

    public int? RutaId { get; set; }
    /// <summary>Posición dentro de la ruta; define el orden en que el lector recorre los predios.</summary>
    public int OrdenEnRuta { get; set; }

    public static Predio Crear(int acueductoId, string codigo, int suscriptorId, string direccion,
        int estrato, CategoriaUso categoria, string? sector = null)
    {
        if (string.IsNullOrWhiteSpace(codigo))
            throw new ExcepcionDominio("El predio necesita código.");
        if (string.IsNullOrWhiteSpace(direccion))
            throw new ExcepcionDominio("El predio necesita dirección.");
        ValidarEstrato(estrato, categoria);

        return new Predio
        {
            AcueductoId = acueductoId,
            Codigo = codigo.Trim().ToUpperInvariant(),
            SuscriptorId = suscriptorId,
            Direccion = direccion.Trim(),
            Estrato = estrato,
            CategoriaUso = categoria,
            Sector = Suscriptor.Limpiar(sector)
        };
    }

    public static void ValidarEstrato(int estrato, CategoriaUso categoria)
    {
        if (categoria == CategoriaUso.Residencial && estrato is < 1 or > 6)
            throw new ExcepcionDominio("Un predio residencial lleva estrato entre 1 y 6.");
        if (estrato is < 0 or > 6)
            throw new ExcepcionDominio("El estrato va de 0 a 6.");
    }
}

/// <summary>Ruta de lectura: la unidad que descarga la PWA y por la que se recorren los predios.</summary>
public class Ruta : EntidadDeAcueducto
{
    public string Nombre { get; set; } = string.Empty;
    /// <summary>Usuario (lector) asignado; null si todavía no tiene.</summary>
    public string? LectorUsuarioId { get; set; }
    public bool Activa { get; set; } = true;
}
