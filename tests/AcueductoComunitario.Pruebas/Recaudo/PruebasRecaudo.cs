using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.Recaudo;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Recaudo;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Infraestructura.Persistencia;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Pruebas.Recaudo;

/// <summary>
/// Recaudo de punta a punta sobre SQLite: FIFO, saldo a favor, comprobantes, caja y reversiones.
/// Las facturas se crean a mano (la facturación es otro módulo): lo que importa aquí es el saldo.
/// </summary>
public sealed class PruebasRecaudo : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly int _acueducto;
    private readonly int _predio;
    private readonly int _periodo1;
    private readonly int _periodo2;
    private readonly int _tarifa;
    private readonly int _efectivo;
    private readonly int _transferencia;
    private const string Cajero = "cajero";

    public PruebasRecaudo()
    {
        using (var db = _base.Crear(new AcueductoActual()))
        {
            var acueducto = Acueducto.Crear("Tobía Chica", "tobia");
            db.Add(acueducto);
            db.SaveChanges();
            _acueducto = acueducto.Id;
        }

        using (var db = _base.CrearPara(_acueducto))
        {
            var suscriptor = Suscriptor.Crear(_acueducto, TipoDocumento.CedulaCiudadania, "1001", "Ana Pérez");
            db.Add(suscriptor);
            db.SaveChanges();
            var predio = Predio.Crear(_acueducto, "P-001", suscriptor.Id, "Vereda Centro", 2, CategoriaUso.Residencial);
            var tarifa = Tarifa.Crear(_acueducto, "Tarifa 2027", new DateOnly(2027, 1, 1));
            var p1 = Periodo.Crear(_acueducto, 1, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30), Periodicidad.Bimestral);
            var p2 = Periodo.Crear(_acueducto, 2, "2027-02", new DateOnly(2027, 3, 1), new DateOnly(2027, 4, 30), new DateOnly(2027, 5, 15), new DateOnly(2027, 5, 30), Periodicidad.Bimestral);
            var efectivo = new MedioPago { AcueductoId = _acueducto, Nombre = "Efectivo", Tipo = TipoMedioPago.Efectivo };
            var transferencia = new MedioPago { AcueductoId = _acueducto, Nombre = "Transferencia", Tipo = TipoMedioPago.Transferencia, ExigeComprobante = true };
            db.AddRange(predio, tarifa, p1, p2, efectivo, transferencia);
            db.SaveChanges();
            _predio = predio.Id;
            _tarifa = tarifa.Id;
            _periodo1 = p1.Id;
            _periodo2 = p2.Id;
            _efectivo = efectivo.Id;
            _transferencia = transferencia.Id;
        }
    }

    // ─── Ayudas ────────────────────────────────────────────────────────────────

    private AcueductoDbContext Db(string usuario = Cajero) => _base.CrearPara(_acueducto, usuario);

    private int Factura(AcueductoDbContext db, long numero, int periodoId, decimal total, DateOnly vencimiento)
    {
        var f = new Factura
        {
            AcueductoId = _acueducto, Numero = numero, PeriodoId = periodoId, PredioId = _predio, SuscriptorId = db.Predios.Single(p => p.Id == _predio).SuscriptorId,
            TarifaId = _tarifa, EmisionUtc = _base.Reloj.AhoraUtc, Vencimiento = vencimiento, Suspension = vencimiento.AddDays(15),
            Subtotal = total, Total = total, Saldo = total, PredioCodigo = "P-001", SuscriptorNombre = "Ana Pérez", Direccion = "Vereda Centro",
            Estrato = 2, TarifaAplicadaJson = "{}"
        };
        db.Add(f);
        db.SaveChanges();
        return f.Id;
    }

    private static RegistrarPagoManejador Registrador(AcueductoDbContext db, string usuario = Cajero) =>
        new(db, db.AcueductoActual, new UsuarioDePrueba(usuario), new RelojFijo(DateTime.UtcNow), new RegistrarPagoValidador());

    private static Task<Compartido.Contratos.ResultadoPagoDto> PagarAsync(AcueductoDbContext db, int predio, decimal valor, int medio, string? comprobante = null, string usuario = Cajero) =>
        Registrador(db, usuario).ManejarAsync(new RegistrarPago(predio, valor, medio, comprobante, null), CancellationToken.None);

    private static Task<Compartido.Contratos.ResultadoDto> AbrirCajaAsync(AcueductoDbContext db, decimal baseInicial, string usuario = Cajero) =>
        new AbrirCajaManejador(db, db.AcueductoActual, new UsuarioDePrueba(usuario), new RelojFijo(DateTime.UtcNow))
            .ManejarAsync(new AbrirCaja(baseInicial), CancellationToken.None);

    private decimal Saldo(int facturaId)
    {
        using var db = Db();
        return db.Facturas.Single(f => f.Id == facturaId).Saldo;
    }

    // ─── Pruebas ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task FIFO_aplica_a_la_mas_antigua_primero_y_deja_la_ultima_parcial()
    {
        int vieja, nueva;
        using (var db = Db())
        {
            vieja = Factura(db, 1, _periodo1, 30000, new DateOnly(2027, 3, 15));
            nueva = Factura(db, 2, _periodo2, 40000, new DateOnly(2027, 5, 15));
        }

        using (var db = Db())
        {
            await AbrirCajaAsync(db, 0);
            var r = await PagarAsync(db, _predio, 50000, _efectivo);

            Assert.True(r.Exito, r.Mensaje);
            Assert.Collection(r.Aplicaciones,
                a => { Assert.Equal(1, a.FacturaNumero); Assert.Equal(30000, a.Valor); },
                a => { Assert.Equal(2, a.FacturaNumero); Assert.Equal(20000, a.Valor); });
            Assert.Equal(0, r.SaldoAFavor);
        }

        Assert.Equal(0, Saldo(vieja));
        Assert.Equal(20000, Saldo(nueva));
        using (var db = Db())
        {
            Assert.Equal(EstadoFactura.Pagada, db.Facturas.Single(f => f.Id == vieja).Estado);
            Assert.Equal(EstadoFactura.PagadaParcial, db.Facturas.Single(f => f.Id == nueva).Estado);
        }
    }

    [Fact]
    public async Task Un_pago_mayor_que_la_deuda_deja_saldo_a_favor_y_ese_saldo_se_aplica_a_la_factura_siguiente()
    {
        int primera;
        using (var db = Db()) primera = Factura(db, 1, _periodo1, 30000, new DateOnly(2027, 3, 15));

        using (var db = Db())
        {
            var r = await PagarAsync(db, _predio, 50000, _transferencia, comprobante: "TR-1");
            Assert.True(r.Exito, r.Mensaje);
            Assert.Equal(20000, r.SaldoAFavor);
        }
        Assert.Equal(0, Saldo(primera));

        // Llega la factura del siguiente periodo: el saldo a favor se gasta antes que el pago nuevo.
        int segunda;
        using (var db = Db()) segunda = Factura(db, 2, _periodo2, 45000, new DateOnly(2027, 5, 15));

        using (var db = Db())
        {
            var estado = await new EstadoDeCuentaManejador(db, new RelojFijo(DateTime.UtcNow)).ManejarAsync(new EstadoDeCuenta(_predio), CancellationToken.None);
            Assert.Equal(20000, estado!.SaldoAFavor);

            var r = await PagarAsync(db, _predio, 10000, _transferencia, comprobante: "TR-2");
            Assert.True(r.Exito, r.Mensaje);
            Assert.Equal(0, r.SaldoAFavor);
        }

        // 45.000 − 20.000 (a favor) − 10.000 (nuevo) = 15.000 pendientes, y el pago viejo ya no tiene saldo a favor.
        Assert.Equal(15000, Saldo(segunda));
        using (var db = Db())
        {
            Assert.Equal(0, db.Pagos.Single(p => p.Comprobante == "TR-1").SaldoAFavor);
            var aplicacionesDelViejo = db.PagosAplicaciones.Where(a => a.PagoId == db.Pagos.Single(p => p.Comprobante == "TR-1").Id).ToList();
            Assert.Equal(2, aplicacionesDelViejo.Count);                 // 30.000 a la primera y 20.000 a la segunda
            Assert.Equal(50000, aplicacionesDelViejo.Sum(a => a.Valor)); // valor del pago = aplicaciones + saldo a favor (0)
        }
    }

    [Fact]
    public async Task AplicarSaldoAFavor_gasta_el_saldo_sin_pago_nuevo()
    {
        using (var db = Db())
        {
            var r = await PagarAsync(db, _predio, 20000, _transferencia, comprobante: "TR-1");
            Assert.True(r.Exito, r.Mensaje);
            Assert.Equal(20000, r.SaldoAFavor); // no había facturas
        }
        int factura;
        using (var db = Db()) factura = Factura(db, 1, _periodo1, 30000, new DateOnly(2027, 3, 15));

        using (var db = Db())
        {
            var r = await new AplicarSaldoAFavorManejador(db).ManejarAsync(new AplicarSaldoAFavor(_predio), CancellationToken.None);
            Assert.True(r.Exito);
            Assert.Equal(1, r.Id); // una aplicación
        }
        Assert.Equal(10000, Saldo(factura));
    }

    [Fact]
    public async Task Un_comprobante_repetido_en_el_mismo_medio_se_rechaza_y_uno_faltante_tambien()
    {
        using (var db = Db()) Factura(db, 1, _periodo1, 30000, new DateOnly(2027, 3, 15));

        using (var db = Db())
        {
            var sinComprobante = await PagarAsync(db, _predio, 1000, _transferencia);
            Assert.False(sinComprobante.Exito);
            Assert.Contains("comprobante", sinComprobante.Mensaje);

            var primero = await PagarAsync(db, _predio, 1000, _transferencia, comprobante: "QR-77");
            Assert.True(primero.Exito, primero.Mensaje);
        }
        using (var db = Db())
        {
            var repetido = await PagarAsync(db, _predio, 1000, _transferencia, comprobante: "QR-77");
            Assert.False(repetido.Exito);
            Assert.Contains("ya fue registrado", repetido.Mensaje);
        }
    }

    [Fact]
    public async Task Efectivo_sin_caja_abierta_se_rechaza_y_con_caja_queda_ligado()
    {
        using (var db = Db()) Factura(db, 1, _periodo1, 30000, new DateOnly(2027, 3, 15));

        using (var db = Db())
        {
            var sinCaja = await PagarAsync(db, _predio, 5000, _efectivo);
            Assert.False(sinCaja.Exito);
            Assert.Contains("caja", sinCaja.Mensaje);

            var caja = await AbrirCajaAsync(db, 10000);
            Assert.True(caja.Exito, caja.Mensaje);

            var conCaja = await PagarAsync(db, _predio, 5000, _efectivo);
            Assert.True(conCaja.Exito, conCaja.Mensaje);
            Assert.Equal(caja.Id, db.Pagos.Single(p => p.Id == conCaja.PagoId).CajaSesionId);
        }
    }

    [Fact]
    public async Task Reversar_restituye_el_saldo_marca_el_original_y_no_se_repite()
    {
        int factura;
        using (var db = Db()) factura = Factura(db, 1, _periodo1, 30000, new DateOnly(2027, 3, 15));

        int pagoId;
        using (var db = Db())
        {
            var r = await PagarAsync(db, _predio, 30000, _transferencia, comprobante: "TR-9");
            Assert.True(r.Exito, r.Mensaje);
            pagoId = r.PagoId!.Value;
        }
        Assert.Equal(0, Saldo(factura));

        using (var db = Db("tesorero"))
        {
            var manejador = new ReversarPagoManejador(db, db.AcueductoActual, new UsuarioDePrueba("tesorero"), new RelojFijo(DateTime.UtcNow));
            var r = await manejador.ManejarAsync(new ReversarPago(pagoId, "Se digitó en el predio equivocado"), CancellationToken.None);
            Assert.True(r.Exito, r.Mensaje);

            var original = db.Pagos.Single(p => p.Id == pagoId);
            var reversion = db.Pagos.Single(p => p.Id == r.Id);
            Assert.Equal(EstadoPago.Reversado, original.Estado);
            Assert.Equal(30000, original.Valor);                 // el original conserva sus valores
            Assert.Equal(EstadoPago.Reversion, reversion.Estado);
            Assert.Equal(-30000, reversion.Valor);
            Assert.Equal(pagoId, reversion.ReversaDeId);
            Assert.Null(reversion.Comprobante);
            Assert.Contains("TR-9", reversion.Observacion);
            Assert.Equal(-30000, db.PagosAplicaciones.Where(a => a.PagoId == reversion.Id).Sum(a => a.Valor));

            var otraVez = await manejador.ManejarAsync(new ReversarPago(pagoId, "de nuevo"), CancellationToken.None);
            Assert.False(otraVez.Exito);
            var laReversion = await manejador.ManejarAsync(new ReversarPago(reversion.Id, "la reversión"), CancellationToken.None);
            Assert.False(laReversion.Exito);
        }

        Assert.Equal(30000, Saldo(factura));
        using var db2 = Db();
        Assert.Equal(EstadoFactura.Emitida, db2.Facturas.Single(f => f.Id == factura).Estado);
    }

    [Fact]
    public async Task Cerrar_caja_calcula_el_esperado_con_efectivo_y_reversiones_y_no_con_transferencias()
    {
        using (var db = Db())
        {
            Factura(db, 1, _periodo1, 100000, new DateOnly(2027, 3, 15));
            Assert.True((await AbrirCajaAsync(db, 20000)).Exito);
            Assert.True((await PagarAsync(db, _predio, 30000, _efectivo)).Exito);
            var reversable = await PagarAsync(db, _predio, 10000, _efectivo);
            Assert.True(reversable.Exito);
            Assert.True((await PagarAsync(db, _predio, 25000, _transferencia, comprobante: "TR-1")).Exito);

            var reversar = new ReversarPagoManejador(db, db.AcueductoActual, new UsuarioDePrueba(Cajero), new RelojFijo(DateTime.UtcNow));
            Assert.True((await reversar.ManejarAsync(new ReversarPago(reversable.PagoId!.Value, "error de digitación"), CancellationToken.None)).Exito);

            var abierta = await new CajaAbiertaDelUsuarioManejador(db, new UsuarioDePrueba(Cajero)).ManejarAsync(new CajaAbiertaDelUsuario(), CancellationToken.None);
            Assert.NotNull(abierta);
            Assert.Equal(50000, abierta!.EfectivoEsperadoAhora); // 20.000 base + 30.000 + 10.000 − 10.000 (la transferencia no cuenta)

            var cierre = await new CerrarCajaManejador(db, new UsuarioDePrueba(Cajero), new RelojFijo(DateTime.UtcNow))
                .ManejarAsync(new CerrarCaja(Contado: 48000, "faltó un billete"), CancellationToken.None);
            Assert.True(cierre.Exito, cierre.Mensaje);

            var caja = db.CajasSesiones.Single(c => c.Id == cierre.Id);
            Assert.Equal(EstadoCaja.Cerrada, caja.Estado);
            Assert.Equal(50000, caja.Esperado);
            Assert.Equal(48000, caja.Contado);
            Assert.Equal(-2000, caja.Diferencia);
        }
    }

    [Fact]
    public async Task No_se_abre_una_segunda_caja_al_mismo_cajero_pero_si_a_otro()
    {
        using var db = Db();
        Assert.True((await AbrirCajaAsync(db, 0)).Exito);
        var segunda = await AbrirCajaAsync(db, 0);
        Assert.False(segunda.Exito);
        Assert.Contains("caja abierta", segunda.Mensaje);
        Assert.True((await AbrirCajaAsync(db, 0, usuario: "otro-cajero")).Exito);
    }

    [Fact]
    public async Task Un_pago_de_otro_acueducto_no_ve_las_facturas_de_este()
    {
        int otroAcueducto;
        using (var db = _base.Crear(new AcueductoActual()))
        {
            var otro = Acueducto.Crear("Otro", "otro");
            db.Add(otro);
            db.SaveChanges();
            otroAcueducto = otro.Id;
        }
        using (var db = Db()) Factura(db, 1, _periodo1, 30000, new DateOnly(2027, 3, 15));

        using var ajeno = _base.CrearPara(otroAcueducto);
        var cuenta = await new EstadoDeCuentaManejador(ajeno, new RelojFijo(DateTime.UtcNow)).ManejarAsync(new EstadoDeCuenta(_predio), CancellationToken.None);
        Assert.Null(cuenta); // el predio no existe para el otro acueducto
    }

    public void Dispose() => _base.Dispose();
}

public sealed class PruebasRepartoFifo
{
    [Fact]
    public void Reparte_en_orden_y_devuelve_el_sobrante()
    {
        var facturas = new[] { new FacturaConSaldo(1, 1, 300), new FacturaConSaldo(2, 2, 200), new FacturaConSaldo(3, 3, 0), new FacturaConSaldo(4, 4, 100) };
        var (abonos, sobrante) = RepartoFifo.Repartir(450, facturas);
        Assert.Collection(abonos,
            a => Assert.Equal((1, 300m), (a.FacturaId, a.Valor)),
            a => Assert.Equal((2, 150m), (a.FacturaId, a.Valor)));
        Assert.Equal(0, sobrante);

        var (todos, sobra) = RepartoFifo.Repartir(1000, facturas);
        Assert.Equal(3, todos.Count);
        Assert.Equal(400, sobra);

        var (nada, todo) = RepartoFifo.Repartir(50, Array.Empty<FacturaConSaldo>());
        Assert.Empty(nada);
        Assert.Equal(50, todo);
    }

    [Fact]
    public void El_rango_del_dia_respeta_la_zona_del_acueducto()
    {
        var (desde, hasta) = PagoConsultas.RangoDelDiaUtc(new DateOnly(2027, 3, 10), "America/Bogota");
        Assert.Equal(new DateTime(2027, 3, 10, 5, 0, 0, DateTimeKind.Utc), desde);
        Assert.Equal(new DateTime(2027, 3, 11, 5, 0, 0, DateTimeKind.Utc), hasta);

        var (d2, h2) = PagoConsultas.RangoDelDiaUtc(new DateOnly(2027, 3, 10), "Zona/Inventada");
        Assert.Equal(TimeSpan.FromDays(1), h2 - d2);
    }
}
