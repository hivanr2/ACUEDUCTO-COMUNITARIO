namespace AcueductoComunitario.Compartido.Contratos;

/// <summary>Inicio de sesión en la API. AcueductoId es opcional: con un solo acueducto se usa ese.</summary>
public sealed record IniciarSesionDto(string Correo, string Contrasena, int? AcueductoId = null);

public sealed record RefrescarSesionDto(string Refresh);

public sealed record SesionDto(string Acceso, string Refresh, DateTime ExpiraUtc, int AcueductoId, string? Rol);
