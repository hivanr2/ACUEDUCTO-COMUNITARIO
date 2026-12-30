namespace AcueductoComunitario.Compartido.Contratos;

/// <summary>Un periodo que todavía admite lecturas, para el selector de la pantalla.</summary>
public sealed record PeriodoLecturaDto(int Id, int Numero, string Nombre, string Estado, DateOnly Inicio, DateOnly Fin);

public sealed record RutaLecturaDto(int Id, string Nombre);

/// <summary>
/// Una fila de la pantalla de lecturas: un predio en su orden de ruta, con o sin lectura todavía.
/// PredioMedidorId es null cuando el predio no tiene medidor activo: ahí no se puede leer.
/// </summary>
public sealed record LecturaFilaDto(
    int PredioId,
    string PredioCodigo,
    string Direccion,
    string SuscriptorNombre,
    int? RutaId,
    int OrdenEnRuta,
    int? PredioMedidorId,
    string? MedidorSerial,
    decimal? LecturaAnterior,
    int? LecturaId,
    decimal? Valor,
    decimal? ConsumoM3,
    string? CategoriaNombre,
    string? CategoriaColor,
    bool Desperdicio,
    string? Estado,
    string? Observacion);

public sealed record ResumenLecturasDto(int Predios, int Leidos, int Pendientes, int Dudosos, int SinMedidor);

/// <summary>Lo que devuelve registrar o corregir una lectura: el consumo que resultó y si quedó dudosa.</summary>
public sealed record ResultadoLecturaDto(
    bool Exito,
    string? Mensaje,
    int? LecturaId = null,
    decimal? LecturaAnterior = null,
    decimal? ConsumoM3 = null,
    string? CategoriaNombre = null,
    string? CategoriaColor = null,
    bool Desperdicio = false,
    string? Estado = null,
    bool Corregida = false,
    bool Dudosa = false,
    string? MotivoDudosa = null)
{
    public static ResultadoLecturaDto Error(string mensaje) => new(false, mensaje);
}

public sealed record FilaRechazadaDto(int Fila, string? Codigo, string Motivo);

/// <summary>Informe de una importación desde Excel: cada fila es independiente y el informe dice cuál quedó.</summary>
public sealed record InformeImportacionDto(
    int FilasLeidas,
    int Registradas,
    int Corregidas,
    int Dudosas,
    IReadOnlyList<FilaRechazadaDto> Rechazadas);
