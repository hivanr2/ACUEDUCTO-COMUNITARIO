using AcueductoComunitario.Aplicacion.Tarifas;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Pruebas.Tarifas;

/// <summary>Versiones de tarifa: una sola vigente por fecha, solo el borrador se edita, y la vigente de una fecha es la correcta.</summary>
public sealed class PruebasTarifas : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly int _acueducto;

    public PruebasTarifas()
    {
        using var db = _base.Crear(new AcueductoActual());
        var a = Acueducto.Crear("Tobía Chica", "tobia", Periodicidad.Bimestral);
        db.AcueductosSet.Add(a);
        db.SaveChanges();
        _acueducto = a.Id;
    }

    private AcueductoDbContext Db() => _base.CrearPara(_acueducto);

    private static readonly List<CargoFijoEntrada> Cargos = [new(1, CategoriaUso.Residencial, 5000)];
    private static readonly List<RangoEntrada> Rangos =
    [
        new(TipoRango.Basico, 0, 16, 1000),
        new(TipoRango.Complementario, 16, 32, 1500),
        new(TipoRango.Suntuario, 32, null, 2000)
    ];

    private async Task<int> CrearVigenteAsync(AcueductoDbContext db, string nombre, DateOnly desde)
    {
        var crear = await new CrearTarifaManejador(db, db.AcueductoActual, new CrearTarifaValidador()).ManejarAsync(new CrearTarifa(nombre, desde), default);
        Assert.True(crear.Exito, crear.Mensaje);
        var editar = await new EditarTarifaManejador(db, db.AcueductoActual, new EditarTarifaValidador())
            .ManejarAsync(new EditarTarifa(crear.Id!.Value, nombre, desde, 0.02m, Cargos, Rangos, []), default);
        Assert.True(editar.Exito, editar.Mensaje);
        var vigente = await new PonerTarifaVigenteManejador(db, db.AcueductoActual).ManejarAsync(new PonerTarifaVigente(crear.Id.Value), default);
        Assert.True(vigente.Exito, vigente.Mensaje);
        return crear.Id.Value;
    }

    [Fact]
    public async Task Poner_vigente_cierra_la_anterior_el_dia_antes()
    {
        using var db = Db();
        var primera = await CrearVigenteAsync(db, "2026", new DateOnly(2026, 1, 1));
        var segunda = await CrearVigenteAsync(db, "2027", new DateOnly(2027, 1, 1));

        using var lectura = Db();
        var t1 = await lectura.Tarifas.SingleAsync(t => t.Id == primera);
        var t2 = await lectura.Tarifas.SingleAsync(t => t.Id == segunda);
        Assert.Equal(EstadoTarifa.Cerrada, t1.Estado);
        Assert.Equal(new DateOnly(2026, 12, 31), t1.VigenteHasta);
        Assert.Equal(EstadoTarifa.Vigente, t2.Estado);
        Assert.Null(t2.VigenteHasta);
    }

    [Fact]
    public async Task Una_version_que_entra_antes_que_la_vigente_no_se_admite()
    {
        using var db = Db();
        await CrearVigenteAsync(db, "2027", new DateOnly(2027, 1, 1));
        var crear = await new CrearTarifaManejador(db, db.AcueductoActual, new CrearTarifaValidador()).ManejarAsync(new CrearTarifa("vieja", new DateOnly(2026, 6, 1)), default);
        await new EditarTarifaManejador(db, db.AcueductoActual, new EditarTarifaValidador())
            .ManejarAsync(new EditarTarifa(crear.Id!.Value, "vieja", new DateOnly(2026, 6, 1), 0, Cargos, Rangos, []), default);

        var r = await new PonerTarifaVigenteManejador(db, db.AcueductoActual).ManejarAsync(new PonerTarifaVigente(crear.Id.Value), default);
        Assert.False(r.Exito);
        Assert.Contains("debe entrar después", r.Mensaje);
    }

    [Fact]
    public async Task Una_tarifa_vigente_no_se_edita()
    {
        using var db = Db();
        var id = await CrearVigenteAsync(db, "2027", new DateOnly(2027, 1, 1));
        var r = await new EditarTarifaManejador(db, db.AcueductoActual, new EditarTarifaValidador())
            .ManejarAsync(new EditarTarifa(id, "2027", new DateOnly(2027, 1, 1), 0, Cargos, Rangos, []), default);
        Assert.False(r.Exito);
        Assert.Contains("borrador", r.Mensaje);
    }

    [Fact]
    public async Task Rangos_con_hueco_se_rechazan_y_la_lista_queda_como_estaba()
    {
        using var db = Db();
        var crear = await new CrearTarifaManejador(db, db.AcueductoActual, new CrearTarifaValidador()).ManejarAsync(new CrearTarifa("x", new DateOnly(2027, 1, 1)), default);
        var editor = new EditarTarifaManejador(db, db.AcueductoActual, new EditarTarifaValidador());
        Assert.True((await editor.ManejarAsync(new EditarTarifa(crear.Id!.Value, "x", new DateOnly(2027, 1, 1), 0, Cargos, Rangos, []), default)).Exito);

        var conHueco = new List<RangoEntrada> { new(TipoRango.Basico, 0, 16, 1000), new(TipoRango.Suntuario, 20, null, 2000) };
        var r = await editor.ManejarAsync(new EditarTarifa(crear.Id.Value, "x", new DateOnly(2027, 1, 1), 0, Cargos, conHueco, []), default);
        Assert.False(r.Exito);

        using var lectura = Db();
        Assert.Equal(3, await lectura.TarifasSet.Where(t => t.Id == crear.Id.Value).SelectMany(t => t.Rangos).CountAsync());
    }

    [Fact]
    public async Task Editar_reemplaza_las_listas_sin_dejar_filas_viejas()
    {
        using var db = Db();
        var crear = await new CrearTarifaManejador(db, db.AcueductoActual, new CrearTarifaValidador()).ManejarAsync(new CrearTarifa("x", new DateOnly(2027, 1, 1)), default);
        var editor = new EditarTarifaManejador(db, db.AcueductoActual, new EditarTarifaValidador());
        Assert.True((await editor.ManejarAsync(new EditarTarifa(crear.Id!.Value, "x", new DateOnly(2027, 1, 1), 0, Cargos, Rangos, []), default)).Exito);

        var dosCargos = new List<CargoFijoEntrada> { new(1, CategoriaUso.Residencial, 6000), new(2, CategoriaUso.Residencial, 6000) };
        var dosRangos = new List<RangoEntrada> { new(TipoRango.Basico, 0, 20, 1100), new(TipoRango.Suntuario, 20, null, 2200) };
        var r = await editor.ManejarAsync(new EditarTarifa(crear.Id.Value, "x2", new DateOnly(2027, 2, 1), 0.01m, dosCargos, dosRangos, [new(1, CategoriaUso.Residencial, TipoAjusteTarifa.Subsidio, 0.5m)]), default);
        Assert.True(r.Exito, r.Mensaje);

        using var lectura = Db();
        var dto = await new ObtenerTarifaManejador(lectura).ManejarAsync(new ObtenerTarifa(crear.Id.Value), default);
        Assert.Equal("x2", dto!.Nombre);
        Assert.Equal(2, dto.CargosFijos.Count);
        Assert.Equal(2, dto.Rangos.Count);
        Assert.Single(dto.Subsidios);
        Assert.Equal(0.01m, dto.TasaInteresMoraMensual);
    }

    [Fact]
    public async Task La_vigente_de_una_fecha_es_la_correcta_entre_tres_versiones()
    {
        using var db = Db();
        await CrearVigenteAsync(db, "2025", new DateOnly(2025, 1, 1));
        await CrearVigenteAsync(db, "2026", new DateOnly(2026, 1, 1));
        await CrearVigenteAsync(db, "2027", new DateOnly(2027, 1, 1));

        var manejador = new TarifaVigenteElManejador(db);
        Assert.Equal("2026", (await manejador.ManejarAsync(new TarifaVigenteEl(new DateOnly(2026, 7, 15)), default))!.Nombre);
        Assert.Equal("2027", (await manejador.ManejarAsync(new TarifaVigenteEl(new DateOnly(2027, 1, 1)), default))!.Nombre);
        Assert.Equal("2025", (await manejador.ManejarAsync(new TarifaVigenteEl(new DateOnly(2025, 12, 31)), default))!.Nombre);
        Assert.Null(await manejador.ManejarAsync(new TarifaVigenteEl(new DateOnly(2024, 6, 1)), default));
    }

    [Fact]
    public async Task Copiar_crea_un_borrador_con_las_mismas_listas_y_simular_liquida()
    {
        using var db = Db();
        var origen = await CrearVigenteAsync(db, "2027", new DateOnly(2027, 1, 1));
        var copia = await new CopiarTarifaManejador(db, db.AcueductoActual).ManejarAsync(new CopiarTarifa(origen, "2028", new DateOnly(2028, 1, 1)), default);
        Assert.True(copia.Exito, copia.Mensaje);

        var dto = await new ObtenerTarifaManejador(db).ManejarAsync(new ObtenerTarifa(copia.Id!.Value), default);
        Assert.Equal("Borrador", dto!.Estado);
        Assert.Equal(3, dto.Rangos.Count);
        Assert.Single(dto.CargosFijos);

        var sim = await new SimularLiquidacionManejador(db).ManejarAsync(new SimularLiquidacion(copia.Id.Value, 1, CategoriaUso.Residencial, 25, 2), default);
        Assert.Null(sim.Error);
        Assert.Equal(10000 + 25000, sim.Subtotal);

        var sinCargo = await new SimularLiquidacionManejador(db).ManejarAsync(new SimularLiquidacion(copia.Id.Value, 3, CategoriaUso.Residencial, 25, 2), default);
        Assert.NotNull(sinCargo.Error);
    }

    public void Dispose() => _base.Dispose();
}
