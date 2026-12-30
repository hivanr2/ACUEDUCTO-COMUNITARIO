using System.Text;
using AcueductoComunitario.Aplicacion;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.Facturacion;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Facturacion;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AcueductoComunitario.Pruebas.Facturacion;

/// <summary>Almacenamiento en memoria: las pruebas no escriben en disco.</summary>
public sealed class AlmacenamientoEnMemoria : IAlmacenamiento
{
    public Dictionary<string, byte[]> Archivos { get; } = [];
    public int Guardados { get; private set; }

    public Task<string> GuardarAsync(int acueductoId, string carpeta, string nombreArchivo, Stream contenido, CancellationToken ct = default)
    {
        using var m = new MemoryStream();
        contenido.CopyTo(m);
        var ruta = $"{acueductoId}/{carpeta}/{nombreArchivo}";
        Archivos[ruta] = m.ToArray();
        Guardados++;
        return Task.FromResult(ruta);
    }

    public Task<Stream?> AbrirAsync(string ruta, CancellationToken ct = default) =>
        Task.FromResult<Stream?>(Archivos.TryGetValue(ruta, out var b) ? new MemoryStream(b) : null);

    public Task EliminarAsync(string ruta, CancellationToken ct = default)
    {
        Archivos.Remove(ruta);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Facturación de punta a punta sobre SQLite: la tarifa de PruebasLiquidador, dos predios, dos periodos.
/// Los manejadores se resuelven por el mediador real (AgregarAplicacion), como en producción.
/// </summary>
public sealed class PruebasFacturacion : IDisposable
{
    private const int AcueductoId = 1;
    private readonly BaseDePrueba _base = new();
    private readonly AlmacenamientoEnMemoria _almacenamiento = new();
    private readonly ServiceProvider _servicios;
    private int _tarifaId, _periodo1, _periodo2, _predioE2, _predioE5;

    public PruebasFacturacion()
    {
        Sembrar();

        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarAplicacion();
        servicios.AddScoped<IAcueductoActual>(_ => { var a = new AcueductoActual(); a.Fijar(AcueductoId); return a; });
        servicios.AddScoped<AcueductoDbContext>(sp => _base.Crear(sp.GetRequiredService<IAcueductoActual>(), "tesorera"));
        servicios.AddScoped<IUnidadDeTrabajo>(sp => sp.GetRequiredService<AcueductoDbContext>());
        servicios.AddSingleton<IReloj>(_base.Reloj);
        servicios.AddScoped<IUsuarioActual>(_ => new UsuarioDePrueba("tesorera"));
        servicios.AddSingleton<IAlmacenamiento>(_almacenamiento);
        servicios.AddSingleton<IGeneradorPdfFactura, GeneradorPdfFacturaQuestPdf>();
        _servicios = servicios.BuildServiceProvider();
    }

    private void Sembrar()
    {
        using var db = _base.CrearPara(AcueductoId);

        var acueducto = Acueducto.Crear("Acueducto de prueba", "prueba", Periodicidad.Bimestral);
        acueducto.Nit = "900.000.000-1";
        acueducto.Municipio = "Nimaima";
        acueducto.CuentaBancariaQr = "Bancolombia ahorros 123-456789-00";
        db.AcueductosSet.Add(acueducto);
        db.SaveChanges();
        Assert.Equal(AcueductoId, acueducto.Id);

        var tarifa = Tarifa.Crear(AcueductoId, "Tarifa 2027", new DateOnly(2027, 1, 1));
        tarifa.TasaInteresMoraMensual = 0.02m;
        tarifa.CargosFijos.AddRange(
        [
            new TarifaCargoFijo { AcueductoId = AcueductoId, Estrato = 2, CategoriaUso = CategoriaUso.Residencial, Valor = 5000 },
            new TarifaCargoFijo { AcueductoId = AcueductoId, Estrato = 5, CategoriaUso = CategoriaUso.Residencial, Valor = 10000 },
        ]);
        tarifa.Rangos.AddRange(
        [
            new TarifaRango { AcueductoId = AcueductoId, Tipo = TipoRango.Basico, M3Desde = 0, M3Hasta = 16, ValorM3 = 1000 },
            new TarifaRango { AcueductoId = AcueductoId, Tipo = TipoRango.Complementario, M3Desde = 16, M3Hasta = 32, ValorM3 = 1500 },
            new TarifaRango { AcueductoId = AcueductoId, Tipo = TipoRango.Suntuario, M3Desde = 32, M3Hasta = null, ValorM3 = 2000 },
        ]);
        tarifa.Subsidios.AddRange(
        [
            new TarifaSubsidio { AcueductoId = AcueductoId, Estrato = 2, CategoriaUso = CategoriaUso.Residencial, Tipo = TipoAjusteTarifa.Subsidio, Porcentaje = 0.40m },
            new TarifaSubsidio { AcueductoId = AcueductoId, Estrato = 5, CategoriaUso = CategoriaUso.Residencial, Tipo = TipoAjusteTarifa.Contribucion, Porcentaje = 0.20m },
        ]);
        tarifa.PonerVigente();
        db.TarifasSet.Add(tarifa);

        var p1 = Periodo.Crear(AcueductoId, 1, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28),
            new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30), Periodicidad.Bimestral);
        var p2 = Periodo.Crear(AcueductoId, 2, "2027-02", new DateOnly(2027, 3, 1), new DateOnly(2027, 4, 30),
            new DateOnly(2027, 5, 15), new DateOnly(2027, 5, 30), Periodicidad.Bimestral);
        db.PeriodosSet.AddRange(p1, p2);

        var s1 = Suscriptor.Crear(AcueductoId, TipoDocumento.CedulaCiudadania, "1001", "Ana Pérez");
        var s2 = Suscriptor.Crear(AcueductoId, TipoDocumento.CedulaCiudadania, "1002", "Luis Gómez");
        db.SuscriptoresSet.AddRange(s1, s2);
        db.SaveChanges();

        var pe2 = Predio.Crear(AcueductoId, "P-001", s1.Id, "Vereda Centro casa 1", 2, CategoriaUso.Residencial);
        var pe5 = Predio.Crear(AcueductoId, "P-002", s2.Id, "Vereda Centro casa 2", 5, CategoriaUso.Residencial);
        db.PrediosSet.AddRange(pe2, pe5);
        db.SaveChanges();

        // Consumos del periodo 1: 25 m³ el estrato 2, 40 m³ el estrato 5. (La lectura la crea el módulo de lecturas;
        // aquí se escribe el consumo con su lectura mínima para respetar la llave foránea.)
        var medidor = Medidor.Crear(AcueductoId, "M-1", 0);
        var medidor2 = Medidor.Crear(AcueductoId, "M-2", 0);
        db.MedidoresSet.AddRange(medidor, medidor2);
        db.SaveChanges();
        var pm1 = PredioMedidor.Instalar(AcueductoId, pe2.Id, medidor.Id, new DateOnly(2026, 1, 1));
        var pm2 = PredioMedidor.Instalar(AcueductoId, pe5.Id, medidor2.Id, new DateOnly(2026, 1, 1));
        db.PrediosMedidoresSet.AddRange(pm1, pm2);
        db.SaveChanges();

        ConsumoDe(db, p1.Id, pe2.Id, pm1.Id, 100, 125);
        ConsumoDe(db, p1.Id, pe5.Id, pm2.Id, 200, 240);
        db.SaveChanges();

        _tarifaId = tarifa.Id;
        _periodo1 = p1.Id;
        _periodo2 = p2.Id;
        _predioE2 = pe2.Id;
        _predioE5 = pe5.Id;
    }

    private static void ConsumoDe(AcueductoDbContext db, int periodoId, int predioId, int predioMedidorId, decimal anterior, decimal actual)
    {
        var lectura = Lectura.Registrar(AcueductoId, periodoId, predioMedidorId, actual, new DateTime(2027, 2, 27, 10, 0, 0, DateTimeKind.Utc), OrigenLectura.Web, Guid.NewGuid());
        db.LecturasSet.Add(lectura);
        db.SaveChanges();
        db.ConsumosSet.Add(Consumo.Calcular(AcueductoId, lectura, predioId, anterior));
    }

    private IServiceScope Ambito() => _servicios.CreateScope();

    private async Task<InformeFacturacionDto> FacturarAsync(int periodoId)
    {
        using var ambito = Ambito();
        return await ambito.ServiceProvider.GetRequiredService<IMediador>().EnviarAsync(new FacturarPeriodo(periodoId));
    }

    [Fact]
    public async Task Facturar_el_periodo_emite_una_factura_por_predio_con_los_totales_del_liquidador()
    {
        var informe = await FacturarAsync(_periodo1);

        Assert.True(informe.Exito, informe.Error);
        Assert.Equal(2, informe.FacturasEmitidas);
        Assert.Equal(0, informe.PrediosSinConsumo);
        Assert.Empty(informe.PrediosSaltados);
        Assert.Equal((1L, 2L), (informe.PrimerNumero, informe.UltimoNumero));

        using var db = _base.CrearPara(AcueductoId);
        var facturas = await db.FacturasSet.Include(f => f.Detalles).OrderBy(f => f.Numero).ToListAsync();
        var e2 = facturas.Single(f => f.PredioId == _predioE2);
        var e5 = facturas.Single(f => f.PredioId == _predioE5);

        // Estrato 2, 25 m³ bimestrales: cargo 10.000 + básico 25.000, subsidio 40 % = 21.000 (PruebasLiquidador).
        Assert.Equal(35000, e2.Subtotal);
        Assert.Equal(-14000, e2.Subsidio);
        Assert.Equal(21000, e2.Total);
        Assert.Equal(21000, e2.Saldo);
        Assert.Equal(0, e2.SaldoAnterior);
        Assert.Equal(EstadoFactura.Emitida, e2.Estado);
        Assert.Equal("P-001", e2.PredioCodigo);
        Assert.Equal("Ana Pérez", e2.SuscriptorNombre);
        Assert.Equal((100m, 125m, 25m), (e2.LecturaAnterior, e2.LecturaActual, e2.ConsumoM3));
        Assert.Equal(new DateOnly(2027, 3, 15), e2.Vencimiento);
        Assert.True(e2.SinAutorizacionDatos);
        Assert.Contains("\"Meses\":2", e2.TarifaAplicadaJson);
        Assert.Contains("\"Ajuste\":\"Subsidio\"", e2.TarifaAplicadaJson);
        Assert.Equal(3, e2.Detalles.Count);
        Assert.Equal(_tarifaId, e2.TarifaId);

        // Estrato 5, 40 m³: 20.000 + 32.000 + 12.000 = 64.000 + contribución 20 % = 76.800.
        Assert.Equal(76800, e5.Total);
        Assert.Equal(12800, e5.Subsidio);

        Assert.Equal(21000 + 76800, informe.TotalFacturado);
        Assert.Equal(EstadoPeriodo.Facturado, (await db.PeriodosSet.FirstAsync(p => p.Id == _periodo1)).Estado);
    }

    [Fact]
    public async Task Volver_a_facturar_no_duplica_ni_salta_numeros()
    {
        await FacturarAsync(_periodo1);
        var segunda = await FacturarAsync(_periodo1);

        Assert.True(segunda.Exito);
        Assert.Equal(0, segunda.FacturasEmitidas);
        Assert.Equal(2, segunda.PrediosYaFacturados);

        using var db = _base.CrearPara(AcueductoId);
        Assert.Equal(2, await db.FacturasSet.CountAsync());
        Assert.Equal([1L, 2L], await db.FacturasSet.OrderBy(f => f.Numero).Select(f => f.Numero).ToListAsync());
    }

    [Fact]
    public async Task El_segundo_periodo_arrastra_el_saldo_anterior_y_cobra_interes_sobre_lo_vencido()
    {
        await FacturarAsync(_periodo1);

        // El periodo 2 empieza el 01/03 y la factura del periodo 1 vence el 15/03: todavía no está vencida al
        // inicio del periodo 2, así que arrastra saldo sin interés. Para probar el interés, se corre el
        // vencimiento hacia atrás como si fuera de un periodo más viejo.
        using (var db = _base.CrearPara(AcueductoId))
        {
            var f = await db.FacturasSet.FirstAsync(x => x.PredioId == _predioE2);
            f.Vencimiento = new DateOnly(2027, 2, 15);
            await db.SaveChangesAsync();
        }

        // El predio estrato 2 no tiene consumo en el periodo 2: se factura con 0 m³ (solo cargo fijo).
        var informe = await FacturarAsync(_periodo2);
        Assert.True(informe.Exito, informe.Error);
        Assert.Equal(2, informe.FacturasEmitidas);
        Assert.Equal(2, informe.PrediosSinConsumo);
        Assert.Equal((3L, 4L), (informe.PrimerNumero, informe.UltimoNumero));

        using var db2 = _base.CrearPara(AcueductoId);
        var e2 = await db2.FacturasSet.Include(f => f.Detalles).FirstAsync(f => f.PeriodoId == _periodo2 && f.PredioId == _predioE2);
        var e5 = await db2.FacturasSet.FirstAsync(f => f.PeriodoId == _periodo2 && f.PredioId == _predioE5);

        // Estrato 2: cargo 10.000 − subsidio 4.000 = 6.000; saldo anterior 21.000 vencido; interés 21.000 × 2 % × 2 = 840.
        Assert.Equal(21000, e2.SaldoAnterior);
        Assert.Equal(840, e2.Interes);
        Assert.Equal(6000 + 21000 + 840, e2.Total);
        Assert.Contains(e2.Detalles, d => d.ConceptoCodigo == Concepto.Codigos.SaldoAnterior && d.Valor == 21000);
        Assert.Contains(e2.Detalles, d => d.ConceptoCodigo == Concepto.Codigos.InteresMora && d.Valor == 840);

        // Estrato 5: saldo anterior 76.800 que NO está vencido al 01/03: sin interés.
        Assert.Equal(76800, e5.SaldoAnterior);
        Assert.Equal(0, e5.Interes);
        Assert.Equal(0, e5.ConsumoM3);
    }

    [Fact]
    public async Task Sin_tarifa_vigente_no_se_factura_nada()
    {
        using (var db = _base.CrearPara(AcueductoId))
        {
            var t = await db.TarifasSet.FirstAsync();
            t.Cerrar(new DateOnly(2027, 1, 31));
            await db.SaveChangesAsync();
        }

        var informe = await FacturarAsync(_periodo1);

        Assert.False(informe.Exito);
        Assert.Contains("tarifa vigente", informe.Error);
        using var db2 = _base.CrearPara(AcueductoId);
        Assert.Equal(0, await db2.FacturasSet.CountAsync());
        Assert.Equal(EstadoPeriodo.Abierto, (await db2.PeriodosSet.FirstAsync(p => p.Id == _periodo1)).Estado);
    }

    [Fact]
    public async Task Una_nota_negativa_baja_el_saldo_y_una_que_lo_deje_negativo_se_rechaza()
    {
        await FacturarAsync(_periodo1);
        int facturaId;
        using (var db = _base.CrearPara(AcueductoId))
            facturaId = (await db.FacturasSet.FirstAsync(f => f.PredioId == _predioE2)).Id;

        using var ambito = Ambito();
        var mediador = ambito.ServiceProvider.GetRequiredService<IMediador>();

        var nota = await mediador.EnviarAsync(new EmitirNotaAjuste(facturaId, "Lectura mal tomada", -5000));
        Assert.True(nota.Exito, nota.Mensaje);

        var detalle = await mediador.ConsultarAsync(new ObtenerFactura(facturaId));
        Assert.NotNull(detalle);
        Assert.Equal(21000, detalle.Total);            // el total emitido no cambia
        Assert.Equal(16000, detalle.Saldo);
        Assert.Equal("PagadaParcial", detalle.Estado);
        Assert.Single(detalle.Notas);
        Assert.Equal("tesorera", detalle.Notas[0].UsuarioId);

        var excesiva = await mediador.EnviarAsync(new EmitirNotaAjuste(facturaId, "Demasiado", -20000));
        Assert.False(excesiva.Exito);
        Assert.Contains("saldo negativo", excesiva.Mensaje);

        var sinMotivo = await mediador.EnviarAsync(new EmitirNotaAjuste(facturaId, "", -100));
        Assert.False(sinMotivo.Exito);
    }

    [Fact]
    public async Task El_pdf_se_genera_una_vez_y_su_hash_queda_en_la_factura()
    {
        await FacturarAsync(_periodo1);
        int facturaId;
        using (var db = _base.CrearPara(AcueductoId))
            facturaId = (await db.FacturasSet.FirstAsync(f => f.PredioId == _predioE2)).Id;

        ArchivoPdfDto primero, segundo;
        using (var ambito = Ambito())
            primero = await ambito.ServiceProvider.GetRequiredService<IMediador>().EnviarAsync(new GenerarPdfFactura(facturaId));
        using (var ambito = Ambito())
            segundo = await ambito.ServiceProvider.GetRequiredService<IMediador>().EnviarAsync(new GenerarPdfFactura(facturaId));

        Assert.True(primero.Exito, primero.Mensaje);
        Assert.NotNull(primero.Contenido);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(primero.Contenido, 0, 4));
        Assert.Equal("factura-1.pdf", primero.NombreArchivo);
        Assert.Equal(64, primero.Hash!.Length);

        Assert.True(segundo.Exito);
        Assert.Equal(primero.Hash, segundo.Hash);
        Assert.Equal(primero.Contenido, segundo.Contenido);
        Assert.Equal(1, _almacenamiento.Guardados);

        using var db2 = _base.CrearPara(AcueductoId);
        var factura = await db2.FacturasSet.FirstAsync(f => f.Id == facturaId);
        Assert.Equal(primero.Hash, factura.HashPdf);
        Assert.NotNull(factura.RutaPdf);
    }

    [Fact]
    public async Task Anular_solo_se_permite_sin_pagos_y_el_estado_de_cuenta_la_deja_fuera()
    {
        await FacturarAsync(_periodo1);
        int facturaId;
        using (var db = _base.CrearPara(AcueductoId))
            facturaId = (await db.FacturasSet.FirstAsync(f => f.PredioId == _predioE5)).Id;

        using var ambito = Ambito();
        var mediador = ambito.ServiceProvider.GetRequiredService<IMediador>();

        var sinMotivo = await mediador.EnviarAsync(new AnularFactura(facturaId, " "));
        Assert.False(sinMotivo.Exito);

        var anulada = await mediador.EnviarAsync(new AnularFactura(facturaId, "Predio duplicado"));
        Assert.True(anulada.Exito, anulada.Mensaje);

        var estado = await mediador.ConsultarAsync(new EstadoDeCuentaDelPredio(_predioE5));
        Assert.NotNull(estado);
        Assert.Equal(0, estado.TotalAdeudado);
        Assert.Empty(estado.FacturasConSaldo);

        var lista = await mediador.ConsultarAsync(new ListarFacturas(PeriodoId: _periodo1, Estado: EstadoFactura.Anulada));
        Assert.Equal(1, lista.Total);
        Assert.Equal("P-002", lista.Filas[0].PredioCodigo);
    }

    public void Dispose()
    {
        _servicios.Dispose();
        _base.Dispose();
    }
}
