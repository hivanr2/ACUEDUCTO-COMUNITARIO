using AcueductoComunitario.Compartido;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.Extensions.Options;

namespace AcueductoComunitario.Pruebas.Aislamiento;

/// <summary>
/// En modo Local el acueducto es el que está en la base; AcueductoLocalId es solo un respaldo.
/// El 30/12/2026 la configuración inicial fallaba con «No existe el acueducto 1» en una base
/// recién creada, porque la resolución dependía de la configuración y no de la base.
/// </summary>
public sealed class PruebasAcueductoLocal : IDisposable
{
    private readonly BaseDePrueba _base = new();

    private static AcueductoLocal Resolver(int? configurado) =>
        new(Options.Create(new OpcionesSistema { Modo = ModoOperacion.Local, AcueductoLocalId = configurado }));

    private int CrearAcueducto(string codigo)
    {
        using var db = _base.Crear(new AcueductoActual());
        var a = Acueducto.Crear("Acueducto " + codigo, codigo, Periodicidad.Bimestral);
        db.AcueductosSet.Add(a);
        db.SaveChanges();
        return a.Id;
    }

    [Fact]
    public async Task Base_vacia_no_tiene_acueducto_local()
    {
        using var db = _base.Crear(new AcueductoActual());
        Assert.Null(await Resolver(configurado: 1).IdAsync(db));
    }

    [Fact]
    public async Task Sin_configuracion_el_acueducto_local_es_el_unico_de_la_base()
    {
        var id = CrearAcueducto("tobia");
        using var db = _base.Crear(new AcueductoActual());
        Assert.Equal(id, await Resolver(configurado: null).IdAsync(db));
    }

    [Fact]
    public async Task El_configurado_manda_cuando_existe_y_se_ignora_cuando_no()
    {
        var primero = CrearAcueducto("uno");
        var segundo = CrearAcueducto("dos");
        using var db = _base.Crear(new AcueductoActual());

        Assert.Equal(segundo, await Resolver(configurado: segundo).IdAsync(db));
        Assert.Equal(primero, await Resolver(configurado: 999).IdAsync(db));
    }

    [Fact]
    public async Task Despues_de_fijar_se_responde_sin_consultar_la_base()
    {
        var resolver = Resolver(configurado: null);
        resolver.Fijar(7);
        using var db = _base.Crear(new AcueductoActual());
        Assert.Equal(7, await resolver.IdAsync(db));
    }

    public void Dispose() => _base.Dispose();
}
