using System.Security.Claims;
using AcueductoComunitario.Compartido;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Seguridad;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Identidad;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AcueductoComunitario.Pruebas.Identidad;

public sealed class PruebasSesion : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly ServiceProvider _servicios;
    private readonly int _tobia;
    private readonly int _otro;

    public PruebasSesion()
    {
        using (var db = _base.Crear(new AcueductoActual()))
        {
            var tobia = Acueducto.Crear("Tobía Chica", "tobia-chica");
            var otro = Acueducto.Crear("Otro", "otro");
            db.AddRange(tobia, otro);
            db.SaveChanges();
            _tobia = tobia.Id;
            _otro = otro.Id;
        }

        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.Configure<OpcionesSistema>(o => { o.Modo = ModoOperacion.Local; o.AcueductoLocalId = _tobia; });
        servicios.AddScoped(_ => _base.Crear(new AcueductoActual()));
        servicios.AddIdentityCore<Usuario>(o => { o.Password.RequiredLength = 10; o.User.RequireUniqueEmail = true; })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AcueductoDbContext>();
        servicios.AddSingleton<AcueductoLocal>();
        servicios.AddScoped<ServicioSesion>();
        _servicios = servicios.BuildServiceProvider();
    }

    [Fact]
    public async Task El_primer_administrador_se_crea_una_sola_vez_con_rol_en_su_acueducto()
    {
        using var scope = _servicios.CreateScope();
        var sesion = scope.ServiceProvider.GetRequiredService<ServicioSesion>();

        Assert.False(await sesion.HayAlgunUsuarioAsync());

        var primero = await sesion.CrearPrimerAdministradorAsync("Ivan", "ivan@tobia.local", "Clave-segura-123", _tobia);
        Assert.True(primero.Exito, primero.Error);
        Assert.False(primero.Usuario!.EsProveedor); // modo Local
        Assert.True(await sesion.HayAlgunUsuarioAsync());

        var db = scope.ServiceProvider.GetRequiredService<AcueductoDbContext>();
        var pertenencia = await db.UsuariosAcueductoSet.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(primero.Usuario.Id, pertenencia.UsuarioId);
        Assert.Equal(_tobia, pertenencia.AcueductoId);
        Assert.Equal(Roles.Administrador, pertenencia.Rol);

        var segundo = await sesion.CrearPrimerAdministradorAsync("Otro", "otro@tobia.local", "Clave-segura-123", _tobia);
        Assert.False(segundo.Exito);

        var validacion = await sesion.ValidarAsync("ivan@tobia.local", "Clave-segura-123");
        Assert.True(validacion.Exito, validacion.Error);
        Assert.False((await sesion.ValidarAsync("ivan@tobia.local", "incorrecta")).Exito);
    }

    [Fact]
    public async Task El_principal_lleva_acueducto_y_rol_y_rechaza_un_acueducto_ajeno()
    {
        using var scope = _servicios.CreateScope();
        var sesion = scope.ServiceProvider.GetRequiredService<ServicioSesion>();
        var creacion = await sesion.CrearPrimerAdministradorAsync("Ivan", "ivan@tobia.local", "Clave-segura-123", _tobia);
        var usuario = creacion.Usuario!;

        var principal = await sesion.ConstruirPrincipalAsync(usuario, _tobia);
        Assert.Equal(usuario.Id, principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("ivan@tobia.local", principal.FindFirstValue(ClaimTypes.Email));
        Assert.Equal(_tobia.ToString(), principal.FindFirstValue(Reclamos.AcueductoId));
        Assert.Equal(Roles.Administrador, principal.FindFirstValue(Reclamos.Rol));
        Assert.Equal("false", principal.FindFirstValue(Reclamos.EsProveedor));
        Assert.True(principal.Identity!.IsAuthenticated);

        var sinAcueducto = await sesion.ConstruirPrincipalAsync(usuario, null);
        Assert.Null(sinAcueducto.FindFirst(Reclamos.AcueductoId));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sesion.ConstruirPrincipalAsync(usuario, _otro));

        var acueductos = await sesion.AcueductosDeAsync(usuario.Id);
        Assert.Equal(["tobia-chica"], acueductos.Select(a => a.Codigo));
    }

    public void Dispose()
    {
        _servicios.Dispose();
        _base.Dispose();
    }
}
