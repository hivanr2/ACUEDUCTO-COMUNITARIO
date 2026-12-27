using System.Security.Claims;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Seguridad;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Identidad;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AcueductoComunitario.Pruebas.Identidad;

public sealed class PruebasJwt : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly OpcionesJwt _opciones = new()
    {
        Emisor = "AcueductoComunitario.Pruebas",
        Audiencia = "AcueductoComunitario.Campo",
        Clave = "clave-de-prueba-con-mas-de-treinta-y-dos-bytes-0123456789",
        MinutosAcceso = 15,
        DiasRefresh = 30
    };
    private readonly int _acueducto;
    private readonly Usuario _usuario;

    public PruebasJwt()
    {
        using var db = _base.Crear(new AcueductoActual());
        var a = Acueducto.Crear("Tobía Chica", "tobia-chica");
        db.Add(a);
        db.SaveChanges();
        _acueducto = a.Id;

        _usuario = new Usuario
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "tesorero@tobia.local",
            NormalizedUserName = "TESORERO@TOBIA.LOCAL",
            Email = "tesorero@tobia.local",
            NormalizedEmail = "TESORERO@TOBIA.LOCAL",
            NombreCompleto = "Tesorero de prueba",
            Activo = true
        };
        db.Users.Add(_usuario);
        db.Add(UsuarioAcueducto.Crear(_usuario.Id, _acueducto, Roles.Tesorero));
        db.SaveChanges();
    }

    private (AcueductoDbContext Db, EmisorJwt Emisor) Emisor()
    {
        var db = _base.Crear(new AcueductoActual());
        return (db, new EmisorJwt(db, Options.Create(_opciones), _base.Reloj));
    }

    [Fact]
    public async Task El_jwt_lleva_los_claims_y_lo_valida_la_misma_clave()
    {
        var (db, emisor) = Emisor();
        using var _ = db;

        var (token, expira, rol) = await emisor.EmitirAccesoAsync(_usuario, _acueducto);

        Assert.Equal(Roles.Tesorero, rol);
        Assert.Equal(_base.Reloj.AhoraUtc.AddMinutes(15), expira);

        var handler = new JsonWebTokenHandler();
        var resultado = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = _opciones.Emisor,
            ValidAudience = _opciones.Audiencia,
            IssuerSigningKey = _opciones.ClaveSimetrica(),
            ValidateLifetime = false // el reloj de prueba está fijo en 2026; la vigencia se verifica por 'expira'
        });

        Assert.True(resultado.IsValid, resultado.Exception?.Message);
        var identidad = resultado.ClaimsIdentity;
        string? Claim(string largo, string corto) => identidad.FindFirst(largo)?.Value ?? identidad.FindFirst(corto)?.Value;

        Assert.Equal(_usuario.Id, Claim(ClaimTypes.NameIdentifier, "nameid"));
        Assert.Equal(_usuario.Email, Claim(ClaimTypes.Email, "email"));
        Assert.Equal(_acueducto.ToString(), identidad.FindFirst(Reclamos.AcueductoId)?.Value);
        Assert.Equal(Roles.Tesorero, identidad.FindFirst(Reclamos.Rol)?.Value);
        Assert.Equal("false", identidad.FindFirst(Reclamos.EsProveedor)?.Value);
    }

    [Fact]
    public async Task El_refresh_rota_y_el_anterior_queda_revocado()
    {
        var (db, emisor) = Emisor();
        using var _ = db;

        var viejo = await emisor.EmitirRefreshAsync(_usuario.Id, _acueducto);
        var par = await emisor.RotarAsync(viejo);

        Assert.NotNull(par);
        Assert.NotEqual(viejo, par.Refresh);
        Assert.Equal(_acueducto, par.AcueductoId);
        Assert.Equal(Roles.Tesorero, par.Rol);
        Assert.False(string.IsNullOrEmpty(par.Acceso));

        var registroViejo = await db.RefreshTokensSet.SingleAsync(r => r.TokenHash == EmisorJwt.Hash(viejo));
        Assert.True(registroViejo.Revocado);
        Assert.Equal(EmisorJwt.Hash(par.Refresh), registroViejo.ReemplazadoPorHash);

        // El viejo ya no sirve; el nuevo sí.
        Assert.Null(await emisor.RotarAsync(viejo));
        Assert.NotNull(await emisor.RotarAsync(par.Refresh));
    }

    [Fact]
    public async Task Un_refresh_vencido_se_rechaza()
    {
        var (db, emisor) = Emisor();
        using var _ = db;

        var refresh = await emisor.EmitirRefreshAsync(_usuario.Id, _acueducto);
        _base.Reloj.AhoraUtc = _base.Reloj.AhoraUtc.AddDays(31);

        Assert.Null(await emisor.RotarAsync(refresh));
        var registro = await db.RefreshTokensSet.SingleAsync(r => r.TokenHash == EmisorJwt.Hash(refresh));
        Assert.False(registro.Revocado); // vencido, no revocado: simplemente ya no es vigente
        Assert.False(registro.EstaVigente(_base.Reloj.AhoraUtc));
    }

    [Fact]
    public async Task Revocar_deja_el_refresh_inservible()
    {
        var (db, emisor) = Emisor();
        using var _ = db;

        var refresh = await emisor.EmitirRefreshAsync(_usuario.Id, _acueducto);
        Assert.True(await emisor.RevocarAsync(refresh));
        Assert.False(await emisor.RevocarAsync(refresh));
        Assert.Null(await emisor.RotarAsync(refresh));
        Assert.False(await emisor.RevocarAsync("token-que-no-existe"));
    }

    public void Dispose() => _base.Dispose();
}
