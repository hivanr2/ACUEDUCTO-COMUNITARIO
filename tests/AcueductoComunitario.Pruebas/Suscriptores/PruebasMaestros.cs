using AcueductoComunitario.Aplicacion.Suscriptores;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Pruebas.Suscriptores;

/// <summary>
/// Maestros de la fase 1: suscriptores, predios, medidores con historial y rutas. Los manejadores se
/// construyen a mano sobre un DbContext con el acueducto fijado (BaseDePrueba, SQLite en memoria).
/// </summary>
public sealed class PruebasMaestros : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly int _tobia;
    private readonly int _otro;

    public PruebasMaestros()
    {
        using var db = _base.Crear(new AcueductoActual());
        var tobia = Acueducto.Crear("Tobía Chica", "tobia-chica");
        var otro = Acueducto.Crear("Otro", "otro");
        db.AddRange(tobia, otro);
        db.SaveChanges();
        _tobia = tobia.Id;
        _otro = otro.Id;
    }

    private AcueductoDbContext Db(int? acueducto = null) => _base.CrearPara(acueducto ?? _tobia);

    private static async Task<int> SuscriptorAsync(AcueductoDbContext db, string documento, string nombre = "Suscriptor")
    {
        var r = await new CrearSuscriptorManejador(db, db.AcueductoActual, new CrearSuscriptorValidador())
            .ManejarAsync(new CrearSuscriptor(TipoDocumento.CedulaCiudadania, documento, nombre, null, null, null), default);
        Assert.True(r.Exito, r.Mensaje);
        return r.Id!.Value;
    }

    private static async Task<int> PredioAsync(AcueductoDbContext db, string codigo, int suscriptorId, int? rutaId = null)
    {
        var r = await new CrearPredioManejador(db, db.AcueductoActual, new CrearPredioValidador())
            .ManejarAsync(new CrearPredio(codigo, suscriptorId, "Vereda Centro, casa " + codigo, "Centro", 1, CategoriaUso.Residencial, null, null, rutaId, 0), default);
        Assert.True(r.Exito, r.Mensaje);
        return r.Id!.Value;
    }

    private static async Task<int> MedidorAsync(AcueductoDbContext db, string serial)
    {
        var r = await new CrearMedidorManejador(db, db.AcueductoActual, new CrearMedidorValidador())
            .ManejarAsync(new CrearMedidor(serial, "Elster", "1/2", null, 0), default);
        Assert.True(r.Exito, r.Mensaje);
        return r.Id!.Value;
    }

    private static Task<Compartido.Contratos.ResultadoDto> InstalarAsync(AcueductoDbContext db, int predio, int medidor, DateOnly desde, decimal? lecturaFinal = null) =>
        new InstalarMedidorEnPredioManejador(db, db.AcueductoActual)
            .ManejarAsync(new InstalarMedidorEnPredio(predio, medidor, desde, lecturaFinal, "Acta 1"), default);

    [Fact]
    public async Task Un_documento_repetido_se_rechaza_con_mensaje_claro()
    {
        using var db = Db();
        await SuscriptorAsync(db, "1001", "Ana");

        var r = await new CrearSuscriptorManejador(db, db.AcueductoActual, new CrearSuscriptorValidador())
            .ManejarAsync(new CrearSuscriptor(TipoDocumento.CedulaCiudadania, " 1001 ", "Otra Ana", null, null, null), default);

        Assert.False(r.Exito);
        Assert.Contains("1001", r.Mensaje);
    }

    [Fact]
    public async Task El_mismo_documento_vale_en_otro_acueducto()
    {
        using var dbTobia = Db();
        using var dbOtro = Db(_otro);
        await SuscriptorAsync(dbTobia, "1001");
        await SuscriptorAsync(dbOtro, "1001");   // no lanza: la unicidad es por acueducto
        Assert.Single(dbOtro.Suscriptores);
    }

    [Fact]
    public async Task Un_codigo_de_predio_repetido_se_rechaza()
    {
        using var db = Db();
        var s = await SuscriptorAsync(db, "1001");
        await PredioAsync(db, "P-001", s);

        var r = await new CrearPredioManejador(db, db.AcueductoActual, new CrearPredioValidador())
            .ManejarAsync(new CrearPredio("p-001", s, "Otra casa", null, 2, CategoriaUso.Residencial, null, null, null, 0), default);

        Assert.False(r.Exito);
        Assert.Contains("P-001", r.Mensaje);
    }

    [Fact]
    public async Task Instalar_un_medidor_cierra_el_anterior_con_lectura_final_y_acta()
    {
        using var db = Db();
        var s = await SuscriptorAsync(db, "1001");
        var p = await PredioAsync(db, "P-001", s);
        var viejo = await MedidorAsync(db, "M-VIEJO");
        var nuevo = await MedidorAsync(db, "M-NUEVO");

        Assert.True((await InstalarAsync(db, p, viejo, new DateOnly(2026, 1, 10))).Exito);

        var sinLectura = await InstalarAsync(db, p, nuevo, new DateOnly(2026, 12, 1));
        Assert.False(sinLectura.Exito);
        Assert.Contains("lectura final", sinLectura.Mensaje);

        var r = await InstalarAsync(db, p, nuevo, new DateOnly(2026, 12, 1), lecturaFinal: 1234.5m);
        Assert.True(r.Exito, r.Mensaje);

        var historial = await new HistorialMedidoresDelPredioManejador(db).ManejarAsync(new HistorialMedidoresDelPredio(p), default);
        Assert.Equal(2, historial.Count);
        var activo = historial.Single(h => h.Activo);
        var cerrado = historial.Single(h => !h.Activo);
        Assert.Equal("M-NUEVO", activo.Serial);
        Assert.Equal("M-VIEJO", cerrado.Serial);
        Assert.Equal(new DateOnly(2026, 12, 1), cerrado.Hasta);
        Assert.Equal(1234.5m, cerrado.LecturaFinal);
        Assert.Equal("Acta 1", cerrado.Acta);
    }

    [Fact]
    public async Task Un_medidor_activo_en_otro_predio_no_se_instala()
    {
        using var db = Db();
        var s = await SuscriptorAsync(db, "1001");
        var p1 = await PredioAsync(db, "P-001", s);
        var p2 = await PredioAsync(db, "P-002", s);
        var m = await MedidorAsync(db, "M-1");

        Assert.True((await InstalarAsync(db, p1, m, new DateOnly(2026, 1, 10))).Exito);
        var r = await InstalarAsync(db, p2, m, new DateOnly(2026, 2, 1));

        Assert.False(r.Exito);
        Assert.Contains("P-001", r.Mensaje);
        Assert.Single(db.PrediosMedidores.Where(pm => pm.Hasta == null));
    }

    [Fact]
    public async Task Un_predio_con_medidor_no_se_retira_y_sin_medidor_si()
    {
        using var db = Db();
        var s = await SuscriptorAsync(db, "1001");
        var p = await PredioAsync(db, "P-001", s);
        var m = await MedidorAsync(db, "M-1");
        Assert.True((await InstalarAsync(db, p, m, new DateOnly(2026, 1, 10))).Exito);

        var estado = new CambiarEstadoPredioManejador(db, db.AcueductoActual);
        var conMedidor = await estado.ManejarAsync(new CambiarEstadoPredio(p, EstadoPredio.Retirado), default);
        Assert.False(conMedidor.Exito);

        var retiro = await new RetirarMedidorDePredioManejador(db, db.AcueductoActual)
            .ManejarAsync(new RetirarMedidorDePredio(p, new DateOnly(2026, 6, 1), 500, null), default);
        Assert.True(retiro.Exito, retiro.Mensaje);

        var sinMedidor = await estado.ManejarAsync(new CambiarEstadoPredio(p, EstadoPredio.Retirado), default);
        Assert.True(sinMedidor.Exito, sinMedidor.Mensaje);
        Assert.Equal(EstadoPredio.Retirado, db.Predios.Single(x => x.Id == p).Estado);
    }

    [Fact]
    public async Task Reordenar_predios_escribe_OrdenEnRuta_y_deja_al_final_los_que_no_vienen()
    {
        using var db = Db();
        var s = await SuscriptorAsync(db, "1001");
        var ruta = await new CrearRutaManejador(db, db.AcueductoActual, new CrearRutaValidador()).ManejarAsync(new CrearRuta("Ruta Norte", null), default);
        Assert.True(ruta.Exito, ruta.Mensaje);
        var rutaId = ruta.Id!.Value;

        var a = await PredioAsync(db, "A", s, rutaId);   // orden 1
        var b = await PredioAsync(db, "B", s, rutaId);   // orden 2
        var c = await PredioAsync(db, "C", s, rutaId);   // orden 3
        Assert.Equal([1, 2, 3], db.Predios.OrderBy(p => p.Codigo).Select(p => p.OrdenEnRuta).ToList());

        var r = await new ReordenarPrediosDeRutaManejador(db, db.AcueductoActual)
            .ManejarAsync(new ReordenarPrediosDeRuta(rutaId, [c, a]), default);
        Assert.True(r.Exito, r.Mensaje);

        var enRuta = await new PrediosDeRutaManejador(db).ManejarAsync(new PrediosDeRuta(rutaId), default);
        Assert.Equal(["C", "A", "B"], enRuta.Select(p => p.Codigo).ToList());
        Assert.Equal([1, 2, 3], enRuta.Select(p => p.OrdenEnRuta).ToList());

        var ajeno = await new ReordenarPrediosDeRutaManejador(db, db.AcueductoActual)
            .ManejarAsync(new ReordenarPrediosDeRuta(rutaId, [a, 9999]), default);
        Assert.False(ajeno.Exito);
    }

    [Fact]
    public async Task Los_predios_de_un_acueducto_no_se_ven_desde_otro()
    {
        using var dbTobia = Db();
        using var dbOtro = Db(_otro);
        var s = await SuscriptorAsync(dbTobia, "1001");
        await PredioAsync(dbTobia, "P-001", s);

        var desdeOtro = await new BuscarPrediosManejador(dbOtro).ManejarAsync(new BuscarPredios(), default);
        var desdeTobia = await new BuscarPrediosManejador(dbTobia).ManejarAsync(new BuscarPredios(), default);

        Assert.Equal(0, desdeOtro.Total);
        Assert.Equal(1, desdeTobia.Total);
        Assert.Null(await new ObtenerPredioManejador(dbOtro).ManejarAsync(new ObtenerPredio(desdeTobia.Elementos[0].Id), default));
    }

    [Fact]
    public async Task La_busqueda_de_predios_trae_suscriptor_medidor_y_ruta()
    {
        using var db = Db();
        var s = await SuscriptorAsync(db, "1001", "Ana Pérez");
        var ruta = await new CrearRutaManejador(db, db.AcueductoActual, new CrearRutaValidador()).ManejarAsync(new CrearRuta("Ruta Sur", null), default);
        var p = await PredioAsync(db, "P-001", s, ruta.Id);
        var m = await MedidorAsync(db, "M-1");
        Assert.True((await InstalarAsync(db, p, m, new DateOnly(2026, 1, 10))).Exito);

        var pagina = await new BuscarPrediosManejador(db).ManejarAsync(new BuscarPredios("Pérez"), default);
        var fila = Assert.Single(pagina.Elementos);
        Assert.Equal("Ana Pérez", fila.SuscriptorNombre);
        Assert.Equal("M-1", fila.MedidorSerial);
        Assert.Equal("Ruta Sur", fila.RutaNombre);
        Assert.False(fila.TieneAutorizacionDatos);
    }

    [Fact]
    public async Task Un_suscriptor_con_predios_no_se_inactiva()
    {
        using var db = Db();
        var s = await SuscriptorAsync(db, "1001");
        await PredioAsync(db, "P-001", s);

        var r = await new CambiarEstadoSuscriptorManejador(db, db.AcueductoActual).ManejarAsync(new CambiarEstadoSuscriptor(s, false), default);
        Assert.False(r.Exito);
        Assert.True(db.Suscriptores.Single().Activo);
    }

    public void Dispose() => _base.Dispose();
}
