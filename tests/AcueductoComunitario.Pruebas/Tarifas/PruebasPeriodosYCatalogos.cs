using AcueductoComunitario.Aplicacion.Acueductos;
using AcueductoComunitario.Aplicacion.Tarifas;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Pruebas.Tarifas;

/// <summary>Periodos (planillas), categorías de consumo y conceptos.</summary>
public sealed class PruebasPeriodosYCatalogos : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly int _bimestral;
    private readonly int _mensual;

    public PruebasPeriodosYCatalogos()
    {
        using var db = _base.Crear(new AcueductoActual());
        var a = Acueducto.Crear("Bimestral", "bim", Periodicidad.Bimestral);
        var b = Acueducto.Crear("Mensual", "men", Periodicidad.Mensual);
        db.AcueductosSet.AddRange(a, b);
        db.SaveChanges();
        _bimestral = a.Id;
        _mensual = b.Id;
    }

    private static CrearPeriodoManejador Creador(AcueductoDbContext db) => new(db, db.AcueductoActual);

    [Fact]
    public async Task Crear_periodo_numera_consecutivo_y_toma_la_periodicidad_del_acueducto()
    {
        using var bim = _base.CrearPara(_bimestral);
        var p1 = await Creador(bim).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30)), default);
        Assert.True(p1.Exito, p1.Mensaje);
        var p2 = await Creador(bim).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 3, 1), new DateOnly(2027, 4, 30), new DateOnly(2027, 5, 15), new DateOnly(2027, 5, 30)), default);
        Assert.True(p2.Exito, p2.Mensaje);

        var periodos = await bim.Periodos.OrderBy(p => p.Numero).ToListAsync();
        Assert.Equal([1, 2], periodos.Select(p => p.Numero).ToArray());
        Assert.Equal(["2027-01", "2027-02"], periodos.Select(p => p.Nombre).ToArray());
        Assert.All(periodos, p => Assert.Equal(2, p.Meses));

        using var men = _base.CrearPara(_mensual);
        var m = await Creador(men).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 31), new DateOnly(2027, 4, 15), new DateOnly(2027, 4, 30)), default);
        Assert.True(m.Exito, m.Mensaje);
        var mensual = await men.Periodos.SingleAsync();
        Assert.Equal(1, mensual.Numero);          // la numeración es por acueducto
        Assert.Equal(1, mensual.Meses);
        Assert.Equal("2027-03", mensual.Nombre);
    }

    [Fact]
    public async Task Un_periodo_que_se_solapa_o_deja_hueco_sin_aceptar_se_rechaza()
    {
        using var db = _base.CrearPara(_bimestral);
        await Creador(db).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30)), default);

        var solapado = await Creador(db).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 2, 15), new DateOnly(2027, 4, 14), new DateOnly(2027, 4, 30), new DateOnly(2027, 5, 15)), default);
        Assert.False(solapado.Exito);
        Assert.Contains("se cruzan", solapado.Mensaje);

        var conHueco = await Creador(db).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 3, 10), new DateOnly(2027, 5, 9), new DateOnly(2027, 5, 24), new DateOnly(2027, 6, 8)), default);
        Assert.False(conHueco.Exito);
        Assert.Contains("hueco", conHueco.Mensaje);

        var aceptado = await Creador(db).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 3, 10), new DateOnly(2027, 5, 9), new DateOnly(2027, 5, 24), new DateOnly(2027, 6, 8), AceptarHueco: true), default);
        Assert.True(aceptado.Exito, aceptado.Mensaje);
    }

    [Fact]
    public async Task La_sugerencia_arranca_al_dia_siguiente_del_ultimo_y_cubre_los_meses_de_la_periodicidad()
    {
        using var db = _base.CrearPara(_bimestral);
        var reloj = new RelojFijo(new DateTime(2027, 3, 5, 0, 0, 0, DateTimeKind.Utc));

        var vacio = await new SugerirPeriodoManejador(db, db.AcueductoActual, reloj).ManejarAsync(new SugerirPeriodo(), default);
        Assert.Equal(1, vacio.Numero);
        Assert.Equal(new DateOnly(2027, 3, 1), vacio.Inicio);
        Assert.Equal(new DateOnly(2027, 4, 30), vacio.Fin);

        await Creador(db).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30)), default);
        var siguiente = await new SugerirPeriodoManejador(db, db.AcueductoActual, reloj).ManejarAsync(new SugerirPeriodo(), default);
        Assert.Equal(2, siguiente.Numero);
        Assert.Equal("2027-02", siguiente.Nombre);
        Assert.Equal(new DateOnly(2027, 3, 1), siguiente.Inicio);
        Assert.Equal(new DateOnly(2027, 4, 30), siguiente.Fin);
        Assert.Equal(new DateOnly(2027, 5, 15), siguiente.PagoOportuno);
    }

    [Fact]
    public async Task Las_transiciones_del_periodo_van_en_orden()
    {
        using var db = _base.CrearPara(_bimestral);
        var r = await Creador(db).ManejarAsync(new CrearPeriodo(new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30)), default);
        var id = r.Id!.Value;

        var cerrarAbierto = await new CerrarPeriodoManejador(db, db.AcueductoActual).ManejarAsync(new CerrarPeriodo(id), default);
        Assert.False(cerrarAbierto.Exito);

        Assert.True((await new IniciarLecturasPeriodoManejador(db, db.AcueductoActual).ManejarAsync(new IniciarLecturasPeriodo(id), default)).Exito);
        var actual = await new PeriodoActualManejador(db).ManejarAsync(new PeriodoActual(), default);
        Assert.Equal("EnLecturas", actual!.Estado);

        var editarFechas = await new EditarFechasPeriodoManejador(db, db.AcueductoActual)
            .ManejarAsync(new EditarFechasPeriodo(id, new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 20), new DateOnly(2027, 4, 5), null), default);
        Assert.True(editarFechas.Exito, editarFechas.Mensaje);
    }

    [Fact]
    public async Task Categorias_con_hueco_se_rechazan_y_una_lista_contigua_se_guarda()
    {
        using var db = _base.CrearPara(_bimestral);
        var manejador = new GuardarCategoriasConsumoManejador(db, db.AcueductoActual);

        var conHueco = new List<CategoriaConsumoEntrada>
        {
            new(null, "Bajo", 0, 10, "#00FF00"),
            new(null, "Alto", 15, null, "#FF0000")
        };
        var r = await manejador.ManejarAsync(new GuardarCategoriasConsumo(conHueco), default);
        Assert.False(r.Exito);
        Assert.Contains("hueco", r.Mensaje);

        Assert.Throws<ExcepcionDominio>(() => ReglasCategoriasConsumo.Validar([new(null, "Única", 0, 10, "#00FF00")]));   // la última no está abierta
        Assert.Throws<ExcepcionDominio>(() => ReglasCategoriasConsumo.Validar([new(null, "Única", 0, null, "verde")]));   // color inválido

        var contigua = new List<CategoriaConsumoEntrada>
        {
            new(null, "Bajo", 0, 10, "#00ff00"),
            new(null, "Medio", 10, 20, "#FFFF00"),
            new(null, "Alto", 20, null, "#FF0000")
        };
        var ok = await manejador.ManejarAsync(new GuardarCategoriasConsumo(contigua), default);
        Assert.True(ok.Exito, ok.Mensaje);

        var guardadas = await new ListarCategoriasConsumoManejador(db).ManejarAsync(new ListarCategoriasConsumo(), default);
        Assert.Equal(["Bajo", "Medio", "Alto"], guardadas.Select(c => c.Nombre).ToArray());
        Assert.Equal("#00FF00", guardadas[0].Color);
        Assert.Equal("Medio", ReglasCategoriasConsumo.Clasificar(await db.CategoriasConsumo.ToListAsync(), 10)!.Nombre);
        Assert.Equal("Alto", ReglasCategoriasConsumo.Clasificar(await db.CategoriasConsumo.ToListAsync(), 500)!.Nombre);
    }

    [Fact]
    public async Task Los_conceptos_del_sistema_no_se_inactivan_y_los_del_acueducto_si()
    {
        using var db = _base.CrearPara(_bimestral);
        await new SembrarCatalogosManejador(db, db.AcueductoActual).ManejarAsync(new SembrarCatalogos(_bimestral), default);

        var cargoFijo = await db.Conceptos.SingleAsync(c => c.Codigo == AcueductoComunitario.Dominio.Tarifas.Concepto.Codigos.CargoFijo);
        var r = await new CambiarEstadoConceptoManejador(db, db.AcueductoActual).ManejarAsync(new CambiarEstadoConcepto(cargoFijo.Id, false), default);
        Assert.False(r.Exito);
        Assert.Contains("del sistema", r.Mensaje);

        var repetido = await new CrearConceptoManejador(db, db.AcueductoActual, new CrearConceptoValidador())
            .ManejarAsync(new CrearConcepto("cargo_fijo", "Otro", null, true), default);
        Assert.False(repetido.Exito);

        var propio = await new CrearConceptoManejador(db, db.AcueductoActual, new CrearConceptoValidador())
            .ManejarAsync(new CrearConcepto("limpieza-tanque", "Cuota limpieza del tanque", "4135", false), default);
        Assert.True(propio.Exito, propio.Mensaje);
        var inactivar = await new CambiarEstadoConceptoManejador(db, db.AcueductoActual).ManejarAsync(new CambiarEstadoConcepto(propio.Id!.Value, false), default);
        Assert.True(inactivar.Exito);

        var activos = await new ListarConceptosManejador(db).ManejarAsync(new ListarConceptos(), default);
        Assert.DoesNotContain(activos, c => c.Codigo == "LIMPIEZA-TANQUE");
        Assert.Contains(activos, c => c.Codigo == AcueductoComunitario.Dominio.Tarifas.Concepto.Codigos.CargoFijo);
    }

    public void Dispose() => _base.Dispose();
}
