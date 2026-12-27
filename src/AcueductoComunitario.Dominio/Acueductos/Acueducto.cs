using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Acueductos;

public enum Periodicidad
{
    Bimestral = 2,
    Mensual = 1
}

/// <summary>
/// El tenant. Entidad global: no implementa IDeAcueducto.
/// </summary>
public class Acueducto : Entidad
{
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Identificador corto para el subdominio en nube (acueducto-x.sitio.co).</summary>
    public string Codigo { get; set; } = string.Empty;

    public string? Nit { get; set; }
    public string? Municipio { get; set; }
    public string? Departamento { get; set; }

    public Periodicidad Periodicidad { get; set; } = Periodicidad.Bimestral;

    /// <summary>Zona horaria IANA; las fechas se guardan en UTC y se muestran en esta zona.</summary>
    public string ZonaHoraria { get; set; } = "America/Bogota";

    /// <summary>Datos bancarios que se imprimen en el QR de pago de la factura.</summary>
    public string? CuentaBancariaQr { get; set; }

    /// <summary>Configuración adicional del acueducto en JSON (logo, textos, parámetros).</summary>
    public string? ConfiguracionJson { get; set; }

    public bool Activo { get; set; } = true;

    public DateTime CreadoUtc { get; set; } = DateTime.UtcNow;

    public static Acueducto Crear(string nombre, string codigo, Periodicidad periodicidad = Periodicidad.Bimestral)
    {
        if (string.IsNullOrWhiteSpace(nombre))
            throw new ExcepcionDominio("El acueducto necesita un nombre.");
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length > 40 || !codigo.All(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-'))
            throw new ExcepcionDominio("El código del acueducto solo admite letras, dígitos y guiones, hasta 40 caracteres.");

        return new Acueducto
        {
            Nombre = nombre.Trim(),
            Codigo = codigo.Trim().ToLowerInvariant(),
            Periodicidad = periodicidad
        };
    }
}
