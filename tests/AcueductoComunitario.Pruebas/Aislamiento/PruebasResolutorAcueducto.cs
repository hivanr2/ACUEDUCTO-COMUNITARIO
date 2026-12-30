using System.Security.Claims;
using AcueductoComunitario.Compartido;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Identidad;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.Extensions.Options;

namespace AcueductoComunitario.Pruebas.Aislamiento;

/// <summary>La misma regla la aplican el middleware HTTP y el circuito de Blazor; se prueba una vez aquí.</summary>
public sealed class PruebasResolutorAcueducto : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly int _tobia;
    private readonly int _otro;

    public PruebasResolutorAcueducto()
    {
        using var db = _base.Crear(new AcueductoActual());
        var tobia = Acueducto.Crear("Tobía Chica", "tobia", Periodicidad.Bimestral);
        var otro = Acueducto.Crear("Otro", "otro", Periodicidad.Bimestral);
        db.AcueductosSet.AddRange(tobia, otro);
        db.SaveChanges();
        _tobia = tobia.Id;
        _otro = otro.Id;
    }

    private static ResolutorAcueducto Resolutor(ModoOperacion modo, string? dominioBase = null)
    {
        var opciones = Options.Create(new OpcionesSistema { Modo = modo, DominioBase = dominioBase });
        return new ResolutorAcueducto(opciones, new AcueductoLocal(opciones));
    }

    private static ClaimsPrincipal Sesion(int? acueductoId, bool proveedor = false)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "u1") };
        if (acueductoId is int id) claims.Add(new Claim(Reclamos.AcueductoId, id.ToString()));
        if (proveedor) claims.Add(new Claim(Reclamos.EsProveedor, "true"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "prueba"));
    }

    [Fact]
    public async Task En_Local_es_el_acueducto_de_la_base_sin_mirar_la_sesion()
    {
        using var db = _base.Crear(new AcueductoActual());
        var r = await Resolutor(ModoOperacion.Local).ResolverAsync(new ClaimsPrincipal(), host: null, db);
        Assert.Equal(_tobia, r.AcueductoId);
        Assert.False(r.EsProveedor);
    }

    [Fact]
    public async Task En_Nube_manda_el_claim_de_la_sesion()
    {
        using var db = _base.Crear(new AcueductoActual());
        var r = await Resolutor(ModoOperacion.Nube).ResolverAsync(Sesion(_otro), host: null, db);
        Assert.Equal(_otro, r.AcueductoId);
        Assert.False(r.SesionDeOtroAcueducto);
    }

    [Fact]
    public async Task En_Nube_sin_sesion_resuelve_por_subdominio()
    {
        using var db = _base.Crear(new AcueductoActual());
        var r = await Resolutor(ModoOperacion.Nube, "sitio.co").ResolverAsync(new ClaimsPrincipal(), "tobia.sitio.co", db);
        Assert.Equal(_tobia, r.AcueductoId);
    }

    [Fact]
    public async Task Una_sesion_de_otro_acueducto_en_el_subdominio_se_marca_y_el_proveedor_no()
    {
        using var db = _base.Crear(new AcueductoActual());
        var resolutor = Resolutor(ModoOperacion.Nube, "sitio.co");

        var ajena = await resolutor.ResolverAsync(Sesion(_otro), "tobia.sitio.co", db);
        Assert.True(ajena.SesionDeOtroAcueducto);

        var proveedor = await resolutor.ResolverAsync(Sesion(_otro, proveedor: true), "tobia.sitio.co", db);
        Assert.False(proveedor.SesionDeOtroAcueducto);
        Assert.True(proveedor.EsProveedor);
    }

    [Fact]
    public void El_proveedor_sin_acueducto_queda_fijado_como_proveedor_global()
    {
        var actual = new AcueductoActual();
        new ResolucionAcueducto(null, EsProveedor: true, SesionDeOtroAcueducto: false).AplicarA(actual);
        Assert.True(actual.EsProveedor);
        Assert.Equal(-1, actual.AcueductoId);
    }

    public void Dispose() => _base.Dispose();
}
