using AcueductoComunitario.Aplicacion.Lecturas;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Archivos;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using AcueductoComunitario.Aplicacion.Comun;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AcueductoComunitario.Pruebas.Lecturas;

/// <summary>
/// Registro de lecturas y consumos sobre SQLite en memoria. El acueducto 1 tiene dos predios con medidor
/// (P-001 con lectura inicial 100, P-002 con 0), las ocho categorías por defecto y dos periodos.
/// </summary>
public sealed class PruebasLecturas : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private const int Acueducto = 1;
    private int _periodo1, _periodo2, _tramo1, _tramo2, _predio1, _predio2;

    public PruebasLecturas()
    {
        using var db = _base.CrearPara(Acueducto);
        var suscriptor = Suscriptor.Crear(Acueducto, TipoDocumento.CedulaCiudadania, "123", "Ana Pérez");
        db.Add(suscriptor);
        db.SaveChanges();

        var p1 = Predio.Crear(Acueducto, "P-001", suscriptor.Id, "Calle 1", 2, CategoriaUso.Residencial);
        var p2 = Predio.Crear(Acueducto, "P-002", suscriptor.Id, "Calle 2", 1, CategoriaUso.Residencial);
        p1.OrdenEnRuta = 1; p2.OrdenEnRuta = 2;
        var m1 = Medidor.Crear(Acueducto, "SER-1", lecturaInicial: 100);
        var m2 = Medidor.Crear(Acueducto, "SER-2", lecturaInicial: 0);
        db.AddRange(p1, p2, m1, m2);
        db.SaveChanges();
        _predio1 = p1.Id; _predio2 = p2.Id;

        var t1 = PredioMedidor.Instalar(Acueducto, p1.Id, m1.Id, new DateOnly(2026, 1, 1));
        var t2 = PredioMedidor.Instalar(Acueducto, p2.Id, m2.Id, new DateOnly(2026, 1, 1));
        db.AddRange(t1, t2);

        var orden = 1;
        foreach (var (nombre, desde, hasta, color) in CategoriaConsumo.PorDefecto)
            db.Add(new CategoriaConsumo { AcueductoId = Acueducto, Nombre = nombre, M3Desde = desde, M3Hasta = hasta, Color = color, Orden = orden++ });

        var per1 = Periodo.Crear(Acueducto, 1, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30), Periodicidad.Bimestral);
        var per2 = Periodo.Crear(Acueducto, 2, "2027-02", new DateOnly(2027, 3, 1), new DateOnly(2027, 4, 30), new DateOnly(2027, 5, 15), new DateOnly(2027, 5, 30), Periodicidad.Bimestral);
        db.AddRange(per1, per2);
        db.SaveChanges();
        _tramo1 = t1.Id; _tramo2 = t2.Id; _periodo1 = per1.Id; _periodo2 = per2.Id;
    }

    private (AcueductoDbContext db, RegistrarLecturaManejador registrar) Registrador(int acueducto = Acueducto)
    {
        var db = _base.CrearPara(acueducto);
        var actual = db.AcueductoActual;
        var manejador = new RegistrarLecturaManejador(db, actual, new UsuarioDePrueba("lector"), _base.Reloj, new RegistrarLecturaValidador());
        return (db, manejador);
    }

    private static RegistrarLectura Comando(int periodo, int tramo, decimal valor, Guid? clave = null) =>
        new(periodo, tramo, valor, null, OrigenLectura.Web, clave ?? Guid.NewGuid());

    [Fact]
    public async Task La_misma_clave_dos_veces_deja_una_sola_lectura()
    {
        var (db, registrar) = Registrador();
        using (db)
        {
            var clave = Guid.NewGuid();
            var primera = await registrar.ManejarAsync(Comando(_periodo1, _tramo1, 120, clave), default);
            var segunda = await registrar.ManejarAsync(Comando(_periodo1, _tramo1, 120, clave), default);

            Assert.True(primera.Exito);
            Assert.True(segunda.Exito);
            Assert.Equal(primera.LecturaId, segunda.LecturaId);
            Assert.False(segunda.Corregida);
            Assert.Equal(1, await db.Lecturas.CountAsync());
            Assert.Equal(1, await db.Consumos.CountAsync());
        }
    }

    [Fact]
    public async Task El_consumo_es_actual_menos_anterior_y_sin_periodo_previo_usa_la_inicial_del_medidor()
    {
        var (db, registrar) = Registrador();
        using (db)
        {
            var r = await registrar.ManejarAsync(Comando(_periodo1, _tramo1, 112), default);
            Assert.True(r.Exito, r.Mensaje);
            Assert.Equal(100, r.LecturaAnterior);
            Assert.Equal(12, r.ConsumoM3);
            Assert.Equal("Normal", r.CategoriaNombre); // 10 a 20 m³
            Assert.False(r.Dudosa);

            // El periodo siguiente compara contra la lectura del periodo anterior, no contra la inicial.
            var r2 = await registrar.ManejarAsync(Comando(_periodo2, _tramo1, 130), default);
            Assert.Equal(112, r2.LecturaAnterior);
            Assert.Equal(18, r2.ConsumoM3);

            var periodo = await db.Periodos.FirstAsync(p => p.Id == _periodo1);
            Assert.Equal(EstadoPeriodo.EnLecturas, periodo.Estado);
        }
    }

    [Fact]
    public async Task Una_lectura_menor_que_la_anterior_se_rechaza_y_no_se_guarda()
    {
        var (db, registrar) = Registrador();
        using (db)
        {
            var r = await registrar.ManejarAsync(Comando(_periodo1, _tramo1, 95), default);
            Assert.False(r.Exito);
            Assert.Contains("menor que la anterior", r.Mensaje);
            Assert.Equal(0, await db.Lecturas.CountAsync());
        }
    }

    [Fact]
    public async Task Queda_dudosa_cuando_supera_el_doble_del_promedio_y_la_segunda_lectura_del_periodo_es_correccion()
    {
        var (db, registrar) = Registrador();
        using (db)
        {
            // Historia: 10 m³ en el periodo 1.
            Assert.True((await registrar.ManejarAsync(Comando(_periodo1, _tramo1, 110), default)).Exito);

            // Periodo 2: 25 m³, más del doble de 10.
            var dudosa = await registrar.ManejarAsync(Comando(_periodo2, _tramo1, 135), default);
            Assert.True(dudosa.Exito);
            Assert.True(dudosa.Dudosa);
            Assert.Contains("doble del promedio", dudosa.MotivoDudosa);
            Assert.Equal(nameof(EstadoLectura.Dudosa), dudosa.Estado);

            // Se digita de nuevo: corrige, conserva el original y deja de ser dudosa.
            var corregida = await registrar.ManejarAsync(Comando(_periodo2, _tramo1, 122), default);
            Assert.True(corregida.Corregida);
            Assert.False(corregida.Dudosa);
            Assert.Equal(12, corregida.ConsumoM3);
            var lectura = await db.Lecturas.FirstAsync(l => l.Id == corregida.LecturaId);
            Assert.Equal(135, lectura.ValorOriginal);
            Assert.Equal(122, lectura.Valor);
            Assert.Equal("lector", lectura.CorregidaPorUsuarioId);
            Assert.Equal(1, await db.Lecturas.CountAsync(l => l.PeriodoId == _periodo2));
        }
    }

    [Fact]
    public async Task Sin_historia_un_consumo_grande_es_dudoso_y_cae_en_desperdicio()
    {
        var (db, registrar) = Registrador();
        using (db)
        {
            var r = await registrar.ManejarAsync(Comando(_periodo1, _tramo2, 80), default);
            Assert.True(r.Exito);
            Assert.True(r.Dudosa);
            Assert.Equal("Desperdicio", r.CategoriaNombre);
            Assert.True(r.Desperdicio);
        }
    }

    [Theory]
    [InlineData(0, "Sin consumo")]
    [InlineData(3, "Muy bajo")]
    [InlineData(5, "Bajo")]
    [InlineData(19.5, "Normal")]
    [InlineData(45, "Muy alto")]
    public void La_categoria_se_asigna_por_metros_cubicos(double m3, string esperada)
    {
        var orden = 1;
        var categorias = CategoriaConsumo.PorDefecto
            .Select(c => new CategoriaConsumo { Nombre = c.Nombre, M3Desde = c.Desde, M3Hasta = c.Hasta, Color = c.Color, Orden = orden++ })
            .ToList();
        Assert.Equal(esperada, ServicioLecturas.Clasificar(categorias, (decimal)m3)?.Nombre);
    }

    [Fact]
    public async Task La_pantalla_lista_todos_los_predios_con_su_lectura_anterior_y_el_resumen_cuenta_bien()
    {
        var (db, registrar) = Registrador();
        using (db)
        {
            await registrar.ManejarAsync(Comando(_periodo1, _tramo1, 115), default);

            var filas = await new LecturasDelPeriodoManejador(db, db.AcueductoActual, new UsuarioDePrueba("u"), _base.Reloj)
                .ManejarAsync(new LecturasDelPeriodo(_periodo1), default);
            Assert.Equal(2, filas.Count);
            var leido = filas.Single(f => f.PredioCodigo == "P-001");
            var pendiente = filas.Single(f => f.PredioCodigo == "P-002");
            Assert.Equal(115, leido.Valor);
            Assert.Equal(15, leido.ConsumoM3);
            Assert.Null(pendiente.Valor);
            Assert.Equal(0, pendiente.LecturaAnterior);
            Assert.Equal("SER-2", pendiente.MedidorSerial);

            var resumen = await new ResumenDelPeriodoManejador(db).ManejarAsync(new ResumenDelPeriodo(_periodo1), default);
            Assert.Equal(new ResumenLecturasDto(2, 1, 1, 0, 0), resumen);
        }
    }

    [Fact]
    public async Task Otro_acueducto_no_ve_estas_lecturas()
    {
        var (db, registrar) = Registrador();
        using (db) Assert.True((await registrar.ManejarAsync(Comando(_periodo1, _tramo1, 115), default)).Exito);

        using var ajeno = _base.CrearPara(2);
        Assert.Equal(0, await ajeno.Lecturas.CountAsync());
        var r = await new RegistrarLecturaManejador(ajeno, ajeno.AcueductoActual, new UsuarioDePrueba("x"), _base.Reloj, new RegistrarLecturaValidador())
            .ManejarAsync(Comando(_periodo1, _tramo1, 120), default);
        Assert.False(r.Exito); // el periodo del acueducto 1 no existe para el 2
    }

    [Fact]
    public async Task La_importacion_registra_la_fila_buena_y_rechaza_las_malas_con_su_motivo()
    {
        var hojas = new HojasClosedXml();
        var archivo = Libro(
            ["Código", "Lectura", "Observación"],
            ["P-001", 118, "ok"],          // buena: 18 m³
            ["P-999", 50, null],           // predio no existe
            ["P-002", "abc", null],        // no numérico
            ["P-001", 90, null]);          // menor que la anterior (la inicial del medidor es 100)

        var db = _base.CrearPara(Acueducto);
        using (db)
        {
            var informe = await new ImportarLecturasExcelManejador(db, db.AcueductoActual, new UsuarioDePrueba("u"), _base.Reloj, hojas)
                .ManejarAsync(new ImportarLecturasExcel(_periodo1, archivo), default);

            Assert.Equal(4, informe.FilasLeidas);
            Assert.Equal(1, informe.Registradas);
            Assert.Equal(0, informe.Corregidas);
            Assert.Equal(3, informe.Rechazadas.Count);
            Assert.Contains(informe.Rechazadas, r => r.Fila == 3 && r.Motivo.Contains("no existe"));
            Assert.Contains(informe.Rechazadas, r => r.Fila == 4 && r.Motivo.Contains("no es un número"));
            Assert.Contains(informe.Rechazadas, r => r.Fila == 5 && r.Motivo.Contains("menor que la anterior"));

            var lectura = await db.Lecturas.SingleAsync();
            Assert.Equal(118, lectura.Valor);
            Assert.Equal(OrigenLectura.Excel, lectura.Origen);
            Assert.Equal("ok", lectura.Observacion);
        }
    }

    [Fact]
    public async Task La_importacion_acepta_el_serial_del_medidor_y_la_coma_decimal()
    {
        var archivo = Libro(["Serial", "Lectura"], ["SER-2", "7,5"]);
        var db = _base.CrearPara(Acueducto);
        using (db)
        {
            var informe = await new ImportarLecturasExcelManejador(db, db.AcueductoActual, new UsuarioDePrueba("u"), _base.Reloj, new HojasClosedXml())
                .ManejarAsync(new ImportarLecturasExcel(_periodo1, archivo), default);
            Assert.Equal(1, informe.Registradas);
            Assert.Empty(informe.Rechazadas);
            Assert.Equal(7.5m, (await db.Lecturas.SingleAsync()).Valor);
        }
    }

    [Fact]
    public async Task La_plantilla_trae_los_predios_con_medidor_y_su_lectura_anterior()
    {
        var db = _base.CrearPara(Acueducto);
        using (db)
        {
            var hojas = new HojasClosedXml();
            var servicios = new ServiceCollection();
            servicios.AddSingleton<IUnidadDeTrabajo>(db);
            servicios.AddSingleton<IAcueductoActual>(db.AcueductoActual);
            servicios.AddSingleton<IUsuarioActual>(new UsuarioDePrueba("u"));
            servicios.AddSingleton<IReloj>(_base.Reloj);
            servicios.AddSingleton<IManejadorConsulta<LecturasDelPeriodo, IReadOnlyList<LecturaFilaDto>>, LecturasDelPeriodoManejador>();
            servicios.AddSingleton<IMediador, Mediador>();
            var mediador = servicios.BuildServiceProvider().GetRequiredService<IMediador>();

            var bytes = await new GenerarPlantillaLecturasManejador(mediador, hojas).ManejarAsync(new GenerarPlantillaLecturas(_periodo1), default);
            var filas = hojas.LeerPrimeraHoja(bytes);

            Assert.Equal(GenerarPlantillaLecturasManejador.Encabezados, filas[0]);
            Assert.Equal(3, filas.Count);
            Assert.Equal("P-001", filas[1][0]);
            Assert.Equal("100", filas[1][4]);
            Assert.Equal("P-002", filas[2][0]);
            Assert.Equal("0", filas[2][4]);
        }
    }

    private static byte[] Libro(string[] encabezados, params object?[][] filas)
    {
        using var libro = new XLWorkbook();
        var hoja = libro.Worksheets.Add("Lecturas");
        for (var c = 0; c < encabezados.Length; c++) hoja.Cell(1, c + 1).Value = encabezados[c];
        for (var f = 0; f < filas.Length; f++)
            for (var c = 0; c < filas[f].Length; c++)
            {
                var v = filas[f][c];
                var celda = hoja.Cell(f + 2, c + 1);
                switch (v)
                {
                    case null: break;
                    case int i: celda.Value = i; break;
                    case double d: celda.Value = d; break;
                    default: celda.Value = v.ToString(); break;
                }
            }
        using var ms = new MemoryStream();
        libro.SaveAs(ms);
        return ms.ToArray();
    }

    public void Dispose() => _base.Dispose();
}
