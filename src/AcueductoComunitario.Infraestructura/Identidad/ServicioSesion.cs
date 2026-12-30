using System.Security.Claims;
using AcueductoComunitario.Compartido;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Seguridad;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AcueductoComunitario.Infraestructura.Identidad;

public sealed record ResultadoValidacion(Usuario? Usuario, string? Error)
{
    public bool Exito => Usuario is not null;
}

/// <summary>
/// Inicio de sesión y primer administrador. Trabaja sobre las tablas globales (Usuario,
/// UsuarioAcueducto, Acueducto), que no llevan filtro por acueducto.
/// </summary>
public sealed class ServicioSesion(
    UserManager<Usuario> usuarios,
    AcueductoDbContext db,
    IOptions<OpcionesSistema> opciones,
    AcueductoLocal local)
{
    private readonly OpcionesSistema _opciones = opciones.Value;

    /// <summary>En modo Local, el acueducto de esta instalación; null mientras la base no tenga ninguno.</summary>
    public Task<int?> AcueductoLocalAsync(CancellationToken ct = default) => local.IdAsync(db, ct);

    public void FijarAcueductoLocal(int acueductoId) => local.Fijar(acueductoId);

    /// <summary>Valida correo y contraseña; bloquea la cuenta tras 5 intentos fallidos (Lockout de Identity).</summary>
    public async Task<ResultadoValidacion> ValidarAsync(string correo, string contrasena)
    {
        var usuario = await usuarios.FindByEmailAsync(correo.Trim());
        if (usuario is null || !usuario.Activo)
            return new ResultadoValidacion(null, "Correo o contraseña incorrectos.");

        if (await usuarios.IsLockedOutAsync(usuario))
            return new ResultadoValidacion(null, "La cuenta está bloqueada por intentos fallidos. Intente más tarde.");

        if (!await usuarios.CheckPasswordAsync(usuario, contrasena))
        {
            await usuarios.AccessFailedAsync(usuario);
            return new ResultadoValidacion(null, await usuarios.IsLockedOutAsync(usuario)
                ? "La cuenta quedó bloqueada por intentos fallidos. Intente más tarde."
                : "Correo o contraseña incorrectos.");
        }

        await usuarios.ResetAccessFailedCountAsync(usuario);
        return new ResultadoValidacion(usuario, null);
    }

    /// <summary>Acueductos activos en los que el usuario tiene un rol.</summary>
    public Task<List<Acueducto>> AcueductosDeAsync(string usuarioId, CancellationToken ct = default) =>
        db.UsuariosAcueductoSet.IgnoreQueryFilters()
            .Where(ua => ua.UsuarioId == usuarioId && ua.Activo)
            .Join(db.AcueductosSet.IgnoreQueryFilters().Where(a => a.Activo), ua => ua.AcueductoId, a => a.Id, (ua, a) => a)
            .OrderBy(a => a.Nombre)
            .ToListAsync(ct);

    /// <summary>
    /// Claims de la sesión: identidad, acueducto y rol en ese acueducto. Sin acueducto, el principal
    /// solo sirve para elegir uno (o para el Proveedor en el panel global).
    /// </summary>
    public async Task<ClaimsPrincipal> ConstruirPrincipalAsync(Usuario usuario, int? acueductoId, CancellationToken ct = default)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuario.Id),
            new(ClaimTypes.Name, usuario.UserName ?? usuario.Email ?? usuario.Id),
            new(Reclamos.EsProveedor, usuario.EsProveedor ? "true" : "false")
        };
        if (!string.IsNullOrEmpty(usuario.Email))
            claims.Add(new Claim(ClaimTypes.Email, usuario.Email));

        if (acueductoId is int id)
        {
            var rol = await db.UsuariosAcueductoSet.IgnoreQueryFilters()
                .Where(ua => ua.UsuarioId == usuario.Id && ua.AcueductoId == id && ua.Activo)
                .Select(ua => ua.Rol)
                .FirstOrDefaultAsync(ct);

            if (rol is null && !usuario.EsProveedor)
                throw new UnauthorizedAccessException("El usuario no pertenece a ese acueducto.");

            claims.Add(new Claim(Reclamos.AcueductoId, id.ToString()));
            claims.Add(new Claim(Reclamos.Rol, rol ?? Roles.Administrador));
        }

        var identidad = new ClaimsIdentity(claims, "AcueductoComunitario", ClaimTypes.Name, Reclamos.Rol);
        return new ClaimsPrincipal(identidad);
    }

    public Task<bool> HayAlgunUsuarioAsync(CancellationToken ct = default) => usuarios.Users.AnyAsync(ct);

    /// <summary>
    /// Crea el primer administrador de la instalación. Solo mientras no exista ningún usuario.
    /// En modo Nube ese usuario es además el Proveedor.
    /// </summary>
    public async Task<ResultadoValidacion> CrearPrimerAdministradorAsync(
        string nombre, string correo, string contrasena, int acueductoId, CancellationToken ct = default)
    {
        if (await HayAlgunUsuarioAsync(ct))
            return new ResultadoValidacion(null, "Ya existe un usuario; el primer administrador solo se crea en una instalación vacía.");

        if (!await db.AcueductosSet.IgnoreQueryFilters().AnyAsync(a => a.Id == acueductoId, ct))
            return new ResultadoValidacion(null, $"No existe el acueducto {acueductoId}.");

        var usuario = new Usuario
        {
            UserName = correo.Trim(),
            Email = correo.Trim(),
            EmailConfirmed = true,
            NombreCompleto = nombre.Trim(),
            EsProveedor = _opciones.Modo == ModoOperacion.Nube,
            Activo = true
        };

        var creacion = await usuarios.CreateAsync(usuario, contrasena);
        if (!creacion.Succeeded)
            return new ResultadoValidacion(null, string.Join(" ", creacion.Errors.Select(e => e.Description)));

        db.UsuariosAcueductoSet.Add(UsuarioAcueducto.Crear(usuario.Id, acueductoId, Roles.Administrador));
        await db.SaveChangesAsync(ct);

        return new ResultadoValidacion(usuario, null);
    }
}
