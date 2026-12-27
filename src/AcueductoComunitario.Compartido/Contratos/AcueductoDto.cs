namespace AcueductoComunitario.Compartido.Contratos;

/// <summary>Contratos comunes a Api, Web y Campo.</summary>
public sealed record AcueductoDto(int Id, string Codigo, string Nombre, string Periodicidad, string ZonaHoraria);

public sealed record CrearAcueductoDto(string Nombre, string Codigo, string Periodicidad = "Bimestral");

public sealed record UsuarioActualDto(string Id, string Correo, int? AcueductoId, string? Rol, bool EsProveedor);

public sealed record RegistrarAutorizacionDatosDto(
    string DocumentoTitular, string NombreTitular, string Tipo, DateOnly Fecha, string VersionPolitica, string? RutaEvidencia);

public sealed record ResultadoDto(bool Exito, string? Mensaje = null, int? Id = null)
{
    public static ResultadoDto Ok(int? id = null) => new(true, null, id);
    public static ResultadoDto Error(string mensaje) => new(false, mensaje);
}
