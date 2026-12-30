using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Ciclo;

public enum OrigenLectura
{
    Web = 1,
    Excel = 2,
    Pwa = 3,
    Estimada = 4
}

public enum EstadoLectura
{
    Registrada = 1,
    /// <summary>El OCR difiere del valor digitado, o el consumo sale del rango esperado; se resuelve en oficina.</summary>
    Dudosa = 2,
    Corregida = 3,
    Confirmada = 4
}

/// <summary>
/// La lectura del medidor de un predio en un periodo. Nace con una clave de idempotencia: la API acepta
/// la misma clave una sola vez, así que un reenvío desde el celular nunca duplica. Corregir conserva el
/// valor original y quién lo cambió.
/// </summary>
public class Lectura : EntidadDeAcueducto
{
    public int PeriodoId { get; set; }
    public int PredioMedidorId { get; set; }
    /// <summary>Lectura del medidor en m³.</summary>
    public decimal Valor { get; set; }
    /// <summary>Valor digitado antes de una corrección; null si nunca se corrigió.</summary>
    public decimal? ValorOriginal { get; set; }
    public DateTime FechaUtc { get; set; }
    public string? LectorUsuarioId { get; set; }
    public string? RutaFoto { get; set; }
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }
    /// <summary>Precisión del GPS en metros.</summary>
    public decimal? PrecisionGps { get; set; }
    public OrigenLectura Origen { get; set; }
    public decimal? ValorOcr { get; set; }
    /// <summary>0 a 1.</summary>
    public decimal? ConfianzaOcr { get; set; }
    public Guid ClaveIdempotencia { get; set; }
    public EstadoLectura Estado { get; set; } = EstadoLectura.Registrada;
    public string? Observacion { get; set; }
    public string? CorregidaPorUsuarioId { get; set; }
    public DateTime? CorregidaUtc { get; set; }

    public static Lectura Registrar(int acueductoId, int periodoId, int predioMedidorId, decimal valor,
        DateTime fechaUtc, OrigenLectura origen, Guid claveIdempotencia, string? lectorUsuarioId = null)
    {
        if (valor < 0) throw new ExcepcionDominio("La lectura no puede ser negativa.");
        if (claveIdempotencia == Guid.Empty) throw new ExcepcionDominio("La lectura necesita clave de idempotencia.");

        return new Lectura
        {
            AcueductoId = acueductoId,
            PeriodoId = periodoId,
            PredioMedidorId = predioMedidorId,
            Valor = valor,
            FechaUtc = fechaUtc,
            Origen = origen,
            ClaveIdempotencia = claveIdempotencia,
            LectorUsuarioId = lectorUsuarioId
        };
    }

    public void Corregir(decimal nuevoValor, string usuarioId, DateTime ahoraUtc, string? observacion)
    {
        if (nuevoValor < 0) throw new ExcepcionDominio("La lectura no puede ser negativa.");
        ValorOriginal ??= Valor;
        Valor = nuevoValor;
        Estado = EstadoLectura.Corregida;
        CorregidaPorUsuarioId = usuarioId;
        CorregidaUtc = ahoraUtc;
        Observacion = observacion;
    }

    public void MarcarDudosa(string motivo)
    {
        Estado = EstadoLectura.Dudosa;
        Observacion = motivo;
    }

    public void Confirmar() => Estado = EstadoLectura.Confirmada;
}

/// <summary>
/// El consumo derivado de una lectura: m³ entre la lectura anterior y ésta, clasificado en una de las
/// categorías del acueducto (portado de ACUEDUCTO: las 8 categorías y el control de desperdicio).
/// </summary>
public class Consumo : EntidadDeAcueducto
{
    public int LecturaId { get; set; }
    public int PeriodoId { get; set; }
    public int PredioId { get; set; }
    public decimal LecturaAnterior { get; set; }
    public decimal LecturaActual { get; set; }
    public decimal M3 { get; set; }
    public int? CategoriaConsumoId { get; set; }
    public bool Desperdicio { get; set; }
    public bool Autoconsumo { get; set; }
    /// <summary>Promedio de los últimos periodos con el que se comparó, si lo había.</summary>
    public decimal? PromedioAnterior { get; set; }

    public static Consumo Calcular(int acueductoId, Lectura lectura, int predioId, decimal lecturaAnterior)
    {
        if (lectura.Valor < lecturaAnterior)
            throw new ExcepcionDominio($"La lectura {lectura.Valor} es menor que la anterior {lecturaAnterior}: revise el medidor o registre un cambio.");
        return new Consumo
        {
            AcueductoId = acueductoId,
            LecturaId = lectura.Id,
            PeriodoId = lectura.PeriodoId,
            PredioId = predioId,
            LecturaAnterior = lecturaAnterior,
            LecturaActual = lectura.Valor,
            M3 = lectura.Valor - lecturaAnterior
        };
    }
}

/// <summary>Las categorías de consumo del acueducto (portadas: 8 por defecto, configurables), con el color del informe.</summary>
public class CategoriaConsumo : EntidadDeAcueducto
{
    public string Nombre { get; set; } = string.Empty;
    public decimal M3Desde { get; set; }
    public decimal? M3Hasta { get; set; }
    /// <summary>Color hexadecimal (#RRGGBB) para gráficas e informes.</summary>
    public string Color { get; set; } = "#9E9E9E";
    public int Orden { get; set; }

    /// <summary>Las ocho categorías con las que nace cada acueducto, en m³ por periodo.</summary>
    public static readonly (string Nombre, decimal Desde, decimal? Hasta, string Color)[] PorDefecto =
    [
        ("Sin consumo", 0, 1, "#BDBDBD"),
        ("Muy bajo", 1, 5, "#A5D6A7"),
        ("Bajo", 5, 10, "#66BB6A"),
        ("Normal", 10, 20, "#43A047"),
        ("Medio", 20, 30, "#FFEE58"),
        ("Alto", 30, 45, "#FFA726"),
        ("Muy alto", 45, 70, "#EF5350"),
        ("Desperdicio", 70, null, "#B71C1C")
    ];
}
