namespace AcueductoComunitario.Compartido.Contratos;

/// <summary>Una página de resultados de una búsqueda.</summary>
public sealed record PaginaDto<T>(IReadOnlyList<T> Elementos, int Total, int Pagina, int Tamano)
{
    public static PaginaDto<T> Vacia(int pagina, int tamano) => new([], 0, pagina, tamano);
}

// ─── Suscriptores ──────────────────────────────────────────────────────────────

public sealed record SuscriptorDto(
    int Id, string TipoDocumento, string NumeroDocumento, string Nombre, string? Telefono, string? Correo,
    string? Direccion, bool Activo, int CantidadPredios);

public sealed record GuardarSuscriptorDto(
    string TipoDocumento, string NumeroDocumento, string Nombre, string? Telefono, string? Correo, string? Direccion);

// ─── Predios ───────────────────────────────────────────────────────────────────

public sealed record PredioListaDto(
    int Id, string Codigo, string Direccion, string? Sector, int Estrato, string CategoriaUso, string Estado,
    int SuscriptorId, string SuscriptorNombre, int? RutaId, string? RutaNombre, int OrdenEnRuta,
    string? MedidorSerial, bool TieneAutorizacionDatos);

public sealed record PredioDetalleDto(
    int Id, string Codigo, string Direccion, string? Sector, int Estrato, string CategoriaUso, string Estado,
    decimal? Latitud, decimal? Longitud, int? RutaId, string? RutaNombre, int OrdenEnRuta,
    SuscriptorDto Suscriptor, PredioMedidorDto? MedidorActivo, IReadOnlyList<PredioMedidorDto> HistorialMedidores,
    bool TieneAutorizacionDatos);

public sealed record GuardarPredioDto(
    string Codigo, int SuscriptorId, string Direccion, string? Sector, int Estrato, string CategoriaUso,
    decimal? Latitud, decimal? Longitud, int? RutaId, int OrdenEnRuta);

// ─── Medidores ─────────────────────────────────────────────────────────────────

public sealed record MedidorDto(
    int Id, string Serial, string? Marca, string? Diametro, DateOnly? FechaInstalacion, decimal LecturaInicial,
    bool Activo, int? PredioId, string? PredioCodigo);

public sealed record GuardarMedidorDto(string Serial, string? Marca, string? Diametro, DateOnly? FechaInstalacion, decimal LecturaInicial);

/// <summary>Un tramo del historial: qué medidor estuvo en qué predio y entre qué fechas.</summary>
public sealed record PredioMedidorDto(
    int Id, int PredioId, string PredioCodigo, int MedidorId, string Serial, string? Marca,
    DateOnly Desde, DateOnly? Hasta, decimal? LecturaFinal, string? Acta, bool Activo);

public sealed record InstalarMedidorDto(int PredioId, int MedidorId, DateOnly Desde, decimal? LecturaFinalDelAnterior, string? Acta);

public sealed record RetirarMedidorDto(int PredioId, DateOnly Hasta, decimal LecturaFinal, string? Acta);

// ─── Rutas ─────────────────────────────────────────────────────────────────────

public sealed record RutaDto(int Id, string Nombre, string? LectorUsuarioId, bool Activa, int CantidadPredios);

public sealed record GuardarRutaDto(string Nombre, string? LectorUsuarioId);

public sealed record PredioEnRutaDto(int PredioId, string Codigo, string Direccion, string SuscriptorNombre, int OrdenEnRuta, string? MedidorSerial);

// ─── Autorización de datos por predio ──────────────────────────────────────────

public sealed record PredioSinAutorizacionDto(int PredioId, string Codigo, string Direccion, string SuscriptorNombre, string SuscriptorDocumento);
