using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Seguridad;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AcueductoComunitario.Infraestructura.Identidad;

/// <summary>Sección "Jwt" de appsettings.</summary>
public sealed class OpcionesJwt
{
    public const string Seccion = "Jwt";

    public string Emisor { get; set; } = "AcueductoComunitario";
    public string Audiencia { get; set; } = "AcueductoComunitario.Campo";
    public string Clave { get; set; } = string.Empty;
    public int MinutosAcceso { get; set; } = 15;
    public int DiasRefresh { get; set; } = 30;

    public SymmetricSecurityKey ClaveSimetrica()
    {
        if (string.IsNullOrWhiteSpace(Clave) || Encoding.UTF8.GetByteCount(Clave) < 32)
            throw new InvalidOperationException("Jwt:Clave debe tener al menos 32 bytes.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Clave));
    }
}

public sealed record ParTokens(string Acceso, string Refresh, DateTime ExpiraUtc, int AcueductoId, string? Rol);

/// <summary>
/// Emite JWT de acceso de corta vida y refresh tokens persistidos (solo su hash) con rotación:
/// cada refresh se usa una vez, queda revocado y apunta al que lo reemplazó.
/// </summary>
public sealed class EmisorJwt(AcueductoDbContext db, IOptions<OpcionesJwt> opciones, IReloj reloj)
{
    private readonly OpcionesJwt _opciones = opciones.Value;
    private static readonly JsonWebTokenHandler Handler = new();

    public async Task<ParTokens> EmitirParAsync(Usuario usuario, int acueductoId, CancellationToken ct = default)
    {
        var (acceso, expira, rol) = await EmitirAccesoAsync(usuario, acueductoId, ct);
        var refresh = await EmitirRefreshAsync(usuario.Id, acueductoId, ct);
        return new ParTokens(acceso, refresh, expira, acueductoId, rol);
    }

    /// <summary>JWT con NameIdentifier, Email, acueducto, rol en ese acueducto y si es proveedor.</summary>
    public async Task<(string Token, DateTime ExpiraUtc, string? Rol)> EmitirAccesoAsync(Usuario usuario, int acueductoId, CancellationToken ct = default)
    {
        var rol = await db.UsuariosAcueductoSet.IgnoreQueryFilters()
            .Where(u => u.UsuarioId == usuario.Id && u.AcueductoId == acueductoId && u.Activo)
            .Select(u => u.Rol)
            .FirstOrDefaultAsync(ct);

        var ahora = reloj.AhoraUtc;
        var expira = ahora.AddMinutes(_opciones.MinutosAcceso);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuario.Id),
            new(ClaimTypes.Email, usuario.Email ?? string.Empty),
            new(Reclamos.AcueductoId, acueductoId.ToString()),
            new(Reclamos.EsProveedor, usuario.EsProveedor ? "true" : "false")
        };
        if (rol is not null) claims.Add(new Claim(Reclamos.Rol, rol));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _opciones.Emisor,
            Audience = _opciones.Audiencia,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = ahora,
            NotBefore = ahora,
            Expires = expira,
            SigningCredentials = new SigningCredentials(_opciones.ClaveSimetrica(), SecurityAlgorithms.HmacSha256)
        };
        return (Handler.CreateToken(descriptor), expira, rol);
    }

    /// <summary>Genera 64 bytes aleatorios en Base64Url, guarda su hash y devuelve el token en claro.</summary>
    public async Task<string> EmitirRefreshAsync(string usuarioId, int acueductoId, CancellationToken ct = default)
    {
        var enClaro = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        var ahora = reloj.AhoraUtc;
        db.RefreshTokensSet.Add(RefreshToken.Crear(usuarioId, acueductoId, Hash(enClaro), ahora.AddDays(_opciones.DiasRefresh), ahora));
        await db.SaveChangesAsync(ct);
        return enClaro;
    }

    /// <summary>Valida el refresh, lo revoca apuntando al nuevo y emite un par nuevo. null si no es válido.</summary>
    public async Task<ParTokens?> RotarAsync(string tokenEnClaro, CancellationToken ct = default)
    {
        var actual = await BuscarAsync(tokenEnClaro, ct);
        if (actual is null || !actual.EstaVigente(reloj.AhoraUtc)) return null;

        var usuario = await db.Users.FirstOrDefaultAsync(u => u.Id == actual.UsuarioId && u.Activo, ct);
        if (usuario is null) return null;

        var nuevoRefresh = await EmitirRefreshAsync(actual.UsuarioId, actual.AcueductoId, ct);
        actual.Revocar(Hash(nuevoRefresh));
        await db.SaveChangesAsync(ct);

        var (acceso, expira, rol) = await EmitirAccesoAsync(usuario, actual.AcueductoId, ct);
        return new ParTokens(acceso, nuevoRefresh, expira, actual.AcueductoId, rol);
    }

    public async Task<bool> RevocarAsync(string tokenEnClaro, CancellationToken ct = default)
    {
        var actual = await BuscarAsync(tokenEnClaro, ct);
        if (actual is null || actual.Revocado) return false;
        actual.Revocar();
        await db.SaveChangesAsync(ct);
        return true;
    }

    private Task<RefreshToken?> BuscarAsync(string tokenEnClaro, CancellationToken ct)
    {
        var hash = Hash(tokenEnClaro);
        return db.RefreshTokensSet.FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
    }

    public static string Hash(string tokenEnClaro) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tokenEnClaro))).ToLowerInvariant();
}
