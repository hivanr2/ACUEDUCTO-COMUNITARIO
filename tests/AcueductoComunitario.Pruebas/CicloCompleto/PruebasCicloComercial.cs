using AcueductoComunitario.Aplicacion;
using AcueductoComunitario.Aplicacion.Acueductos;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.Facturacion;
using AcueductoComunitario.Aplicacion.Lecturas;
using AcueductoComunitario.Aplicacion.Recaudo;
using AcueductoComunitario.Aplicacion.Suscriptores;
using AcueductoComunitario.Aplicacion.Tarifas;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Recaudo;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Facturacion;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Facturacion;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AcueductoComunitario.Pruebas.CicloCompleto;

/// <summary>
/// El ciclo comercial de punta a punta, SOLO por los comandos públicos y en el orden en que lo hace la
/// oficina: crear el acueducto (siembra catálogos), suscriptor, predio, medidor instalado, tarifa vigente,
/// periodo, lectura, facturación, pago en efectivo con caja, y el estado de cuenta. Es la prueba de que
/// los cinco paquetes de la fase 1 encajan entre sí; cada módulo tiene además las suyas.
/// </summary>
public sealed class PruebasCicloComercial : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly AcueductoActual _actual = new();
    private readonly ServiceProvider _servicios;

    public PruebasCicloComercial()
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarAplicacion();
        servicios.AddScoped<IAcueductoActual>(_ => _actual);
        servicios.AddScoped<AcueductoDbContext>(sp => _base.Crear(sp.GetRequiredService<IAcueductoActual>(), "tesorera"));
        servicios.AddScoped<IUnidadDeTrabajo>(sp => sp.GetRequiredService<AcueductoDbContext>());
        servicios.AddSingleton<IReloj>(_base.Reloj);
        servicios.AddScoped<IUsuarioActual>(_ => new UsuarioDePrueba("tesorera"));
        servicios.AddSingleton<IAlmacenamiento, AlmacenamientoEnMemoria>();
        servicios.AddSingleton<IGeneradorPdfFactura, GeneradorPdfFacturaQuestPdf>();
        _servicios = servicios.BuildServiceProvider();
    }

    private async Task<T> EnviarAsync<T>(IComando<T> comando)
    {
        using var scope = _servicios.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediador>().EnviarAsync(comando);
    }

    private async Task<T> ConsultarAsync<T>(IConsulta<T> consulta)
    {
        using var scope = _servicios.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediador>().ConsultarAsync(consulta);
    }

    private static int IdDe(Compartido.Contratos.ResultadoDto r)
    {
        Assert.True(r.Exito, r.Mensaje);
        return r.Id!.Value;
    }

    [Fact]
    public async Task De_la_creacion_del_acueducto_al_pago_de_la_primera_factura()
    {
        // 1. El acueducto nace con sus catálogos.
        var acueductoId = IdDe(await EnviarAsync(new CrearAcueducto("Acueducto Tobía Chica", "tobia-chica", Periodicidad.Bimestral)));
        _actual.Fijar(acueductoId);
        using (var db = _base.CrearPara(acueductoId))
        {
            Assert.Equal(Concepto.Codigos.DelSistema.Length, await db.Conceptos.CountAsync());
            Assert.Equal(CategoriaConsumo.PorDefecto.Length, await db.CategoriasConsumo.CountAsync());
            Assert.Equal(MedioPago.PorDefecto.Length, await db.MediosPago.CountAsync());
        }

        // 2. Suscriptor, predio y medidor instalado.
        var suscriptorId = IdDe(await EnviarAsync(new CrearSuscriptor(TipoDocumento.CedulaCiudadania, "1012345678", "María Pérez", "3001234567", null, "Vereda Tobía Chica")));
        var predioId = IdDe(await EnviarAsync(new CrearPredio("TC-001", suscriptorId, "Finca La Esperanza", "Tobía Chica", 2, CategoriaUso.Residencial, null, null, null, 0)));
        var medidorId = IdDe(await EnviarAsync(new CrearMedidor("MED-0001", "Elster", "1/2\"", new DateOnly(2026, 12, 1), 100)));
        IdDe(await EnviarAsync(new InstalarMedidorEnPredio(predioId, medidorId, new DateOnly(2026, 12, 1), null, null)));

        // 3. Tarifa 2027, mensual, puesta vigente: cargo fijo 5.000, básico 1.000, complementario 1.500, suntuario 2.000, subsidio 40 % al estrato 2.
        var tarifaId = IdDe(await EnviarAsync(new CrearTarifa("Tarifa 2027", new DateOnly(2027, 1, 1), 0.02m)));
        IdDe(await EnviarAsync(new EditarTarifa(tarifaId, "Tarifa 2027", new DateOnly(2027, 1, 1), 0.02m,
            [new CargoFijoEntrada(2, CategoriaUso.Residencial, 5000)],
            [new RangoEntrada(TipoRango.Basico, 0, 16, 1000), new RangoEntrada(TipoRango.Complementario, 16, 32, 1500), new RangoEntrada(TipoRango.Suntuario, 32, null, 2000)],
            [new SubsidioEntrada(2, CategoriaUso.Residencial, TipoAjusteTarifa.Subsidio, 0.40m)])));
        IdDe(await EnviarAsync(new PonerTarifaVigente(tarifaId)));

        // 4. El primer periodo (bimestre enero-febrero) y la lectura: 125 m³ → 25 m³ de consumo.
        var periodoId = IdDe(await EnviarAsync(new CrearPeriodo(new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30))));
        int predioMedidorId;
        using (var db = _base.CrearPara(acueductoId))
            predioMedidorId = await db.PrediosMedidores.Where(pm => pm.PredioId == predioId && pm.Hasta == null).Select(pm => pm.Id).SingleAsync();
        var lectura = await EnviarAsync(new RegistrarLectura(periodoId, predioMedidorId, 125, null, OrigenLectura.Web, Guid.NewGuid()));
        Assert.True(lectura.Exito, lectura.Mensaje);

        // 5. Facturación: 25 m³ en el bimestre caen todos en el básico (16 × 2 = 32).
        //    Cargo fijo 10.000 + consumo 25.000 = 35.000; subsidio 40 % = -14.000; total 21.000.
        var informe = await EnviarAsync(new FacturarPeriodo(periodoId));
        Assert.Null(informe.Error);
        Assert.Equal(1, informe.FacturasEmitidas);
        Factura factura;
        using (var db = _base.CrearPara(acueductoId))
            factura = await db.Facturas.Include(f => f.Detalles).SingleAsync();
        Assert.Equal(1, factura.Numero);
        Assert.Equal(25, factura.ConsumoM3);
        Assert.Equal(35000, factura.Subtotal);
        Assert.Equal(-14000, factura.Subsidio);
        Assert.Equal(21000, factura.Total);
        Assert.Equal(21000, factura.Saldo);
        Assert.Contains("\"Meses\":2", factura.TarifaAplicadaJson);
        Assert.True(factura.SinAutorizacionDatos, "Sin autorización de datos registrada, la factura lo avisa.");

        // 6. La factura en PDF, con hash estable.
        var pdf = await EnviarAsync(new GenerarPdfFactura(factura.Id));
        Assert.True(pdf.Exito, pdf.Mensaje);

        // 7. Recaudo: caja abierta, pago en efectivo de 15.000 (parcial) y luego 10.000 (cubre y deja 4.000 a favor).
        int efectivoId;
        using (var db = _base.CrearPara(acueductoId))
            efectivoId = await db.MediosPago.Where(m => m.Tipo == TipoMedioPago.Efectivo).Select(m => m.Id).SingleAsync();
        IdDe(await EnviarAsync(new AbrirCaja(50000)));

        var pago1 = await EnviarAsync(new RegistrarPago(predioId, 15000, efectivoId, null, null));
        Assert.True(pago1.Exito, pago1.Mensaje);
        Assert.Equal(15000, pago1.Aplicaciones.Sum(a => a.Valor));

        var pago2 = await EnviarAsync(new RegistrarPago(predioId, 10000, efectivoId, null, null));
        Assert.True(pago2.Exito, pago2.Mensaje);
        Assert.Equal(6000, pago2.Aplicaciones.Sum(a => a.Valor));
        Assert.Equal(4000, pago2.SaldoAFavor);

        var cuenta = await ConsultarAsync(new EstadoDeCuenta(predioId));
        Assert.NotNull(cuenta);
        Assert.Equal(0, cuenta!.TotalAdeudado);
        Assert.Equal(4000, cuenta.SaldoAFavor);

        using (var db = _base.CrearPara(acueductoId))
        {
            var pagada = await db.Facturas.SingleAsync();
            Assert.Equal(EstadoFactura.Pagada, pagada.Estado);
            Assert.Equal(0, pagada.Saldo);
            Assert.Equal(EstadoPeriodo.Facturado, (await db.Periodos.SingleAsync()).Estado);
        }

        // 8. Cierre de caja: base 50.000 + 25.000 en efectivo = 75.000 esperado.
        IdDe(await EnviarAsync(new CerrarCaja(75000, null)));
        using (var db = _base.CrearPara(acueductoId))
        {
            var caja = await db.CajasSesiones.SingleAsync();
            Assert.Equal(75000, caja.Esperado);
            Assert.Equal(0, caja.Diferencia);
        }

        // 9. Segundo periodo: el saldo a favor de 4.000 se aplica solo a la factura nueva.
        var periodo2 = IdDe(await EnviarAsync(new CrearPeriodo(new DateOnly(2027, 3, 1), new DateOnly(2027, 4, 30), new DateOnly(2027, 5, 15), new DateOnly(2027, 5, 30))));
        var lectura2 = await EnviarAsync(new RegistrarLectura(periodo2, predioMedidorId, 145, null, OrigenLectura.Web, Guid.NewGuid()));
        Assert.True(lectura2.Exito, lectura2.Mensaje);
        var informe2 = await EnviarAsync(new FacturarPeriodo(periodo2));
        Assert.Equal(1, informe2.FacturasEmitidas);
        using (var db = _base.CrearPara(acueductoId))
        {
            var segunda = await db.Facturas.SingleAsync(f => f.PeriodoId == periodo2);
            Assert.Equal(2, segunda.Numero);
            Assert.Equal(20, segunda.ConsumoM3);
            Assert.Equal(0, segunda.SaldoAnterior);
            Assert.Equal(segunda.Total - 4000, segunda.Saldo);   // el saldo a favor ya quedó aplicado
            Assert.Equal(EstadoFactura.PagadaParcial, segunda.Estado);
        }
    }

    public void Dispose()
    {
        _servicios.Dispose();
        _base.Dispose();
    }
}
