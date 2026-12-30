using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.Facturacion;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using AcueductoComunitario.Infraestructura.Archivos;
using AcueductoComunitario.Pruebas.Soporte;

namespace AcueductoComunitario.Pruebas.Facturacion;

/// <summary>La auditoría contra la planilla de Excel: la puerta de salida de la fase 1.</summary>
public sealed class PruebasAuditoriaExcel : IDisposable
{
    private const int AcueductoId = 1;
    private readonly BaseDePrueba _base = new();
    private readonly HojasClosedXml _hojas = new();
    private int _periodoId;

    public PruebasAuditoriaExcel()
    {
        using var db = _base.CrearPara(AcueductoId);
        var acueducto = Acueducto.Crear("Prueba", "prueba");
        db.AcueductosSet.Add(acueducto);
        var suscriptor = Suscriptor.Crear(AcueductoId, TipoDocumento.CedulaCiudadania, "1", "Ana");
        db.Add(suscriptor);
        db.SaveChanges();
        var tarifa = Tarifa.Crear(AcueductoId, "T", new DateOnly(2027, 1, 1));
        db.Add(tarifa);
        var periodo = Periodo.Crear(AcueductoId, 1, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 15), new DateOnly(2027, 3, 30), Periodicidad.Bimestral);
        db.Add(periodo);
        db.SaveChanges();
        _periodoId = periodo.Id;

        var n = 1;
        foreach (var (codigo, consumo, total) in new[] { ("TC-001", 25m, 21000m), ("TC-002", 40m, 76800m), ("TC-003", 0m, 6000m) })
        {
            var predio = Predio.Crear(AcueductoId, codigo, suscriptor.Id, "Dir " + codigo, 2, CategoriaUso.Residencial);
            db.Add(predio);
            db.SaveChanges();
            var factura = new Factura
            {
                AcueductoId = AcueductoId, Numero = n++, PeriodoId = periodo.Id, PredioId = predio.Id, SuscriptorId = suscriptor.Id,
                TarifaId = tarifa.Id, EmisionUtc = DateTime.UtcNow, Vencimiento = periodo.PagoOportuno, Suspension = periodo.Suspension,
                LecturaAnterior = 100, LecturaActual = 100 + consumo, ConsumoM3 = consumo, Subtotal = total, Total = total, Saldo = total,
                Subsidio = -14000, PredioCodigo = codigo, SuscriptorNombre = "Ana", Direccion = "Dir", TarifaAplicadaJson = "{}"
            };
            factura.Detalles.Add(new FacturaDetalle { AcueductoId = AcueductoId, ConceptoCodigo = Concepto.Codigos.CargoFijo, ConceptoNombre = "Cargo fijo", Cantidad = 2, ValorUnitario = 5000, Valor = 10000 });
            db.Add(factura);
        }
        db.SaveChanges();
    }

    private byte[] Hoja(params object?[][] filas) =>
        _hojas.Escribir("Planilla", ["Código", "Consumo", "Cargo Fijo", "Subsidio", "TOTAL"], filas.Select(f => (IReadOnlyList<object?>)f).ToList());

    private Task<Compartido.Contratos.AuditoriaExcelDto> Auditar(byte[] archivo, decimal tolerancia = 1)
    {
        using var db = _base.CrearPara(AcueductoId);
        return new AuditarContraExcelManejador(db, _hojas).ManejarAsync(new AuditarContraExcel(_periodoId, archivo, tolerancia), CancellationToken.None);
    }

    [Fact]
    public async Task Una_hoja_igual_a_la_facturacion_no_tiene_diferencias()
    {
        var resultado = await Auditar(Hoja(
            ["TC-001", 25, 10000, 14000, 21000],
            ["TC-002", 40, 10000, 14000, 76800],
            ["TC-003", 0, 10000, 14000, 6000]));

        Assert.True(resultado.Exito, resultado.Mensaje);
        Assert.True(resultado.SinDiferencias);
        Assert.Equal(3, resultado.PrediosComparados);
        Assert.Equal(103800, resultado.TotalHoja);
        Assert.Equal(resultado.TotalHoja, resultado.TotalSistema);
        Assert.Contains("Subsidio", resultado.ColumnasComparadas);
    }

    [Fact]
    public async Task Las_diferencias_se_listan_por_predio_y_cifra_y_se_cuentan_los_que_faltan_de_cada_lado()
    {
        var resultado = await Auditar(Hoja(
            ["tc-001", 25, 10000, 14000, 21500],     // total distinto por 500 (la hoja y el sistema)
            ["TC-002", 41, 10000, 14000, 76800],     // consumo distinto por 1 m³: en volumen no hay tolerancia
            ["TC-999", 5, 10000, 14000, 9000]));     // no existe en el sistema; TC-003 no está en la hoja

        Assert.False(resultado.SinDiferencias);
        Assert.Equal(2, resultado.PrediosComparados);
        Assert.Equal(2, resultado.PrediosConDiferencias);
        var total = Assert.Single(resultado.Diferencias, d => d.PredioCodigo == "TC-001");
        Assert.Equal(("Total", 21500m, 21000m, -500m), (total.Campo, total.ValorHoja, total.ValorSistema, total.Diferencia));
        var consumo = Assert.Single(resultado.Diferencias, d => d.PredioCodigo == "TC-002");
        Assert.Equal("Consumo", consumo.Campo);
        Assert.Equal(["TC-999"], resultado.EnLaHojaSinFactura);
        Assert.Equal(["TC-003"], resultado.FacturadosSinFilaEnLaHoja);
    }

    [Fact]
    public async Task La_tolerancia_absorbe_el_redondeo()
    {
        var resultado = await Auditar(Hoja(["TC-001", 25, 10000, 14000, 21000.4]), tolerancia: 1);
        Assert.Empty(resultado.Diferencias);
        var estricta = await Auditar(Hoja(["TC-001", 25, 10000, 14000, 21000.4]), tolerancia: 0);
        Assert.Single(estricta.Diferencias);
    }

    [Fact]
    public async Task Sin_columna_de_codigo_o_sin_cifras_se_explica()
    {
        var sinCodigo = _hojas.Escribir("P", ["Nombre", "Total"], [new object?[] { "x", 1 }]);
        Assert.False((await Auditar(sinCodigo)).Exito);
        var sinCifras = _hojas.Escribir("P", ["Codigo", "Observacion"], [new object?[] { "TC-001", "x" }]);
        Assert.False((await Auditar(sinCifras)).Exito);
    }

    public void Dispose() => _base.Dispose();
}
