using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Seguridad;

/// <summary>
/// Refresh token de la API. Entidad global: no implementa IDeAcueducto. Se guarda solo el hash
/// SHA-256 del token; el token en claro viaja una vez al cliente.
/// </summary>
public class RefreshToken : Entidad
{
    public string UsuarioId { get; set; } = string.Empty;
    public int AcueductoId { get; set; }

    /// <summary>SHA-256 en hexadecimal (minúsculas) del token en claro.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTime Expira { get; set; }
    public bool Revocado { get; set; }
    public DateTime CreadoUtc { get; set; }

    /// <summary>Hash del token que lo reemplazó al rotar; null si no ha rotado.</summary>
    public string? ReemplazadoPorHash { get; set; }

    public static RefreshToken Crear(string usuarioId, int acueductoId, string tokenHash, DateTime expira, DateTime? creadoUtc = null)
    {
        if (string.IsNullOrWhiteSpace(usuarioId))
            throw new ExcepcionDominio("El refresh token necesita un usuario.");
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new ExcepcionDominio("El refresh token necesita su hash.");

        return new RefreshToken
        {
            UsuarioId = usuarioId,
            AcueductoId = acueductoId,
            TokenHash = tokenHash,
            Expira = expira,
            CreadoUtc = creadoUtc ?? DateTime.UtcNow
        };
    }

    public bool EstaVigente(DateTime ahoraUtc) => !Revocado && ahoraUtc < Expira;

    public void Revocar(string? reemplazadoPorHash = null)
    {
        Revocado = true;
        ReemplazadoPorHash = reemplazadoPorHash;
    }
}
