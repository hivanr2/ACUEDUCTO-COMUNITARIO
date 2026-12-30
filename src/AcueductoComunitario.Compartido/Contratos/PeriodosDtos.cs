namespace AcueductoComunitario.Compartido.Contratos;

// Planillas (periodos). El estado y la periodicidad viajan como texto.

public sealed record PeriodoDto(
    int Id, int Numero, string Nombre, DateOnly Inicio, DateOnly Fin, DateOnly PagoOportuno, DateOnly Suspension,
    DateOnly? Mantenimiento, string Estado, string Periodicidad, int Meses);

/// <summary>Fechas que la pantalla propone para el periodo siguiente, a partir del último y de la periodicidad del acueducto.</summary>
public sealed record PeriodoSugeridoDto(
    int Numero, string Nombre, DateOnly Inicio, DateOnly Fin, DateOnly PagoOportuno, DateOnly Suspension, string Periodicidad);
