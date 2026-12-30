using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Suscriptores;

/// <summary>El aparato. Su historia en los predios está en <see cref="PredioMedidor"/>.</summary>
public class Medidor : EntidadDeAcueducto
{
    public string Serial { get; set; } = string.Empty;
    public string? Marca { get; set; }
    /// <summary>Diámetro en pulgadas (1/2", 3/4", 1").</summary>
    public string? Diametro { get; set; }
    public DateOnly? FechaInstalacion { get; set; }
    /// <summary>Lectura con la que llegó el aparato (m³).</summary>
    public decimal LecturaInicial { get; set; }
    public bool Activo { get; set; } = true;

    public static Medidor Crear(int acueductoId, string serial, decimal lecturaInicial, string? marca = null,
        string? diametro = null, DateOnly? instalacion = null)
    {
        if (string.IsNullOrWhiteSpace(serial))
            throw new ExcepcionDominio("El medidor necesita serial.");
        if (lecturaInicial < 0)
            throw new ExcepcionDominio("La lectura inicial no puede ser negativa.");

        return new Medidor
        {
            AcueductoId = acueductoId,
            Serial = serial.Trim().ToUpperInvariant(),
            LecturaInicial = lecturaInicial,
            Marca = Suscriptor.Limpiar(marca),
            Diametro = Suscriptor.Limpiar(diametro),
            FechaInstalacion = instalacion
        };
    }
}

/// <summary>
/// Historial de medidores de un predio: cada fila es un tramo [Desde, Hasta). El tramo activo tiene
/// Hasta en null; un predio tiene a lo sumo uno activo. Al cambiar el medidor se cierra el tramo con la
/// lectura final y el acta, y se abre otro con la lectura inicial del nuevo.
/// </summary>
public class PredioMedidor : EntidadDeAcueducto
{
    public int PredioId { get; set; }
    public int MedidorId { get; set; }
    public DateOnly Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    /// <summary>Última lectura del medidor saliente (m³).</summary>
    public decimal? LecturaFinal { get; set; }
    /// <summary>Número o ruta del acta de cambio.</summary>
    public string? Acta { get; set; }

    public bool Activo => Hasta is null;

    public static PredioMedidor Instalar(int acueductoId, int predioId, int medidorId, DateOnly desde) => new()
    {
        AcueductoId = acueductoId,
        PredioId = predioId,
        MedidorId = medidorId,
        Desde = desde
    };

    public void Retirar(DateOnly hasta, decimal lecturaFinal, string? acta)
    {
        if (!Activo) throw new ExcepcionDominio("Este medidor ya fue retirado del predio.");
        if (hasta < Desde) throw new ExcepcionDominio("La fecha de retiro no puede ser anterior a la de instalación.");
        if (lecturaFinal < 0) throw new ExcepcionDominio("La lectura final no puede ser negativa.");
        Hasta = hasta;
        LecturaFinal = lecturaFinal;
        Acta = Suscriptor.Limpiar(acta);
    }
}
