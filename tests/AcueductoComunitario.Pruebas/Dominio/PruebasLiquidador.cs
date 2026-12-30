using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;

namespace AcueductoComunitario.Pruebas.Dominio;

/// <summary>
/// El motor de liquidación, caso por caso. La tarifa de prueba es mensual: cargo fijo 5.000 por estrato
/// residencial (10.000 el 5, 20.000 comercial), rangos 0-16 básico a 1.000, 16-32 complementario a 1.500
/// y 32+ suntuario a 2.000; subsidio 40 % al estrato 2 y contribución 20 % al 5 y al comercial.
/// </summary>
public sealed class PruebasLiquidador
{
    private static Tarifa TarifaDePrueba()
    {
        var t = Tarifa.Crear(1, "Tarifa 2027", new DateOnly(2027, 1, 1));
        t.Id = 7;
        t.TasaInteresMoraMensual = 0.02m;
        t.CargosFijos.AddRange(
        [
            new TarifaCargoFijo { Estrato = 1, CategoriaUso = CategoriaUso.Residencial, Valor = 5000 },
            new TarifaCargoFijo { Estrato = 2, CategoriaUso = CategoriaUso.Residencial, Valor = 5000 },
            new TarifaCargoFijo { Estrato = 5, CategoriaUso = CategoriaUso.Residencial, Valor = 10000 },
            new TarifaCargoFijo { Estrato = 0, CategoriaUso = CategoriaUso.Comercial, Valor = 20000 },
        ]);
        t.Rangos.AddRange(
        [
            new TarifaRango { Tipo = TipoRango.Basico, M3Desde = 0, M3Hasta = 16, ValorM3 = 1000 },
            new TarifaRango { Tipo = TipoRango.Complementario, M3Desde = 16, M3Hasta = 32, ValorM3 = 1500 },
            new TarifaRango { Tipo = TipoRango.Suntuario, M3Desde = 32, M3Hasta = null, ValorM3 = 2000 },
        ]);
        t.Subsidios.AddRange(
        [
            new TarifaSubsidio { Estrato = 2, CategoriaUso = CategoriaUso.Residencial, Tipo = TipoAjusteTarifa.Subsidio, Porcentaje = 0.40m },
            new TarifaSubsidio { Estrato = 5, CategoriaUso = CategoriaUso.Residencial, Tipo = TipoAjusteTarifa.Contribucion, Porcentaje = 0.20m },
            new TarifaSubsidio { Estrato = 0, CategoriaUso = CategoriaUso.Comercial, Tipo = TipoAjusteTarifa.Contribucion, Porcentaje = 0.20m },
        ]);
        t.PonerVigente();
        return t;
    }

    [Fact]
    public void Bimestral_escala_cargo_fijo_y_rangos_y_el_subsidio_cubre_cargo_fijo_y_basico()
    {
        // Estrato 2, 25 m³ en el bimestre: todo cae en el básico porque el límite es 16 × 2 = 32.
        var l = Liquidador.Liquidar(TarifaDePrueba(), estrato: 2, CategoriaUso.Residencial, consumoM3: 25, meses: 2);

        Assert.Equal(10000, l.CargoFijo);
        Assert.Equal(25000, l.Consumo);
        Assert.Equal(35000, l.Subtotal);
        Assert.Equal(-14000, l.Subsidio);          // 40 % de (10.000 + 25.000)
        Assert.Equal(21000, l.ValorServicio);
        Assert.Collection(l.Lineas,
            c => Assert.Equal(Concepto.Codigos.CargoFijo, c.ConceptoCodigo),
            b => { Assert.Equal(TipoRango.Basico, b.Rango); Assert.Equal(25, b.Cantidad); },
            s => Assert.Equal(Concepto.Codigos.Subsidio, s.ConceptoCodigo));
    }

    [Fact]
    public void El_consumo_se_reparte_entre_los_tres_rangos()
    {
        // 70 m³ bimestrales: 32 básico, 32 complementario, 6 suntuario.
        var l = Liquidador.Liquidar(TarifaDePrueba(), 1, CategoriaUso.Residencial, 70, 2);

        var basico = l.Lineas.Single(x => x.Rango == TipoRango.Basico);
        var compl = l.Lineas.Single(x => x.Rango == TipoRango.Complementario);
        var sunt = l.Lineas.Single(x => x.Rango == TipoRango.Suntuario);
        Assert.Equal((32, 32000m), (basico.Cantidad, basico.Valor));
        Assert.Equal((32, 48000m), (compl.Cantidad, compl.Valor));
        Assert.Equal((6, 12000m), (sunt.Cantidad, sunt.Valor));
        Assert.Equal(92000, l.Consumo);
    }

    [Fact]
    public void La_contribucion_aplica_a_todo_el_servicio()
    {
        // Estrato 5, 40 m³ bimestrales: cargo 20.000 + básico 32.000 + complementario 12.000 = 64.000; 20 % = 12.800.
        var l = Liquidador.Liquidar(TarifaDePrueba(), 5, CategoriaUso.Residencial, 40, 2);

        Assert.Equal(64000, l.Subtotal);
        Assert.Equal(12800, l.Subsidio);
        Assert.Equal(76800, l.ValorServicio);
        Assert.Contains(l.Lineas, x => x.ConceptoCodigo == Concepto.Codigos.Contribucion);
    }

    [Fact]
    public void Mensual_no_escala_nada()
    {
        var l = Liquidador.Liquidar(TarifaDePrueba(), 1, CategoriaUso.Residencial, 20, meses: 1);

        Assert.Equal(5000, l.CargoFijo);
        Assert.Equal(16, l.Lineas.Single(x => x.Rango == TipoRango.Basico).Cantidad);
        Assert.Equal(4, l.Lineas.Single(x => x.Rango == TipoRango.Complementario).Cantidad);
        Assert.Equal(5000 + 16000 + 6000, l.Subtotal);
    }

    [Fact]
    public void Sin_consumo_solo_hay_cargo_fijo_y_el_subsidio_se_calcula_sobre_el()
    {
        var l = Liquidador.Liquidar(TarifaDePrueba(), 2, CategoriaUso.Residencial, 0, 2);

        Assert.Equal(2, l.Lineas.Count);
        Assert.Equal(10000, l.Subtotal);
        Assert.Equal(-4000, l.Subsidio);
        Assert.Equal(6000, l.ValorServicio);
    }

    [Fact]
    public void Una_categoria_sin_estrato_toma_el_cargo_fijo_de_estrato_cero()
    {
        var l = Liquidador.Liquidar(TarifaDePrueba(), estrato: 0, CategoriaUso.Comercial, 10, 1);
        Assert.Equal(20000, l.CargoFijo);
        Assert.Equal(6000, l.Subsidio);  // contribución 20 % de 30.000
    }

    [Fact]
    public void Sin_cargo_fijo_para_el_estrato_no_se_liquida()
    {
        var ex = Assert.Throws<ExcepcionDominio>(() => Liquidador.Liquidar(TarifaDePrueba(), 3, CategoriaUso.Residencial, 10, 2));
        Assert.Contains("cargo fijo", ex.Message);
    }

    [Fact]
    public void Los_valores_se_redondean_a_pesos_linea_por_linea()
    {
        var t = TarifaDePrueba();
        t.Rangos[0].ValorM3 = 1234.567m;
        var l = Liquidador.Liquidar(t, 1, CategoriaUso.Residencial, 3, 1);
        Assert.Equal(3703.70m, l.Lineas.Single(x => x.Rango == TipoRango.Basico).Valor);
    }

    [Fact]
    public void La_tarifa_aplicada_queda_escalada_y_completa()
    {
        var l = Liquidador.Liquidar(TarifaDePrueba(), 2, CategoriaUso.Residencial, 25, 2);
        var a = l.TarifaAplicada;

        Assert.Equal(7, a.TarifaId);
        Assert.Equal(2, a.Meses);
        Assert.Equal(10000, a.CargoFijoPeriodo);
        Assert.Equal(32, a.Rangos[0].M3Hasta);
        Assert.Null(a.Rangos[2].M3Hasta);
        Assert.Equal(TipoAjusteTarifa.Subsidio, a.Ajuste);
        Assert.Equal(0.40m, a.PorcentajeAjuste);
        Assert.Equal(0.02m, a.TasaInteresMoraMensual);
    }

    [Fact]
    public void El_interes_de_mora_es_simple_y_a_pesos()
    {
        Assert.Equal(2000, Liquidador.InteresMora(50000, 0.02m, 2));
        Assert.Equal(0, Liquidador.InteresMora(0, 0.02m, 2));
        Assert.Equal(0, Liquidador.InteresMora(50000, 0, 2));
    }

    [Fact]
    public void Los_rangos_deben_ser_contiguos_desde_cero_y_el_ultimo_abierto()
    {
        var hueco = new List<TarifaRango>
        {
            new() { Tipo = TipoRango.Basico, M3Desde = 0, M3Hasta = 16, ValorM3 = 1 },
            new() { Tipo = TipoRango.Suntuario, M3Desde = 20, M3Hasta = null, ValorM3 = 1 },
        };
        Assert.Throws<ExcepcionDominio>(() => Tarifa.ValidarRangos(hueco));

        var cerrado = new List<TarifaRango> { new() { Tipo = TipoRango.Basico, M3Desde = 0, M3Hasta = 16, ValorM3 = 1 } };
        Assert.Throws<ExcepcionDominio>(() => Tarifa.ValidarRangos(cerrado));

        var noEmpiezaEnCero = new List<TarifaRango> { new() { Tipo = TipoRango.Basico, M3Desde = 1, M3Hasta = null, ValorM3 = 1 } };
        Assert.Throws<ExcepcionDominio>(() => Tarifa.ValidarRangos(noEmpiezaEnCero));
    }

    [Fact]
    public void Una_tarifa_rige_dentro_de_su_rango_tambien_cerrada_y_nunca_en_borrador()
    {
        var t = TarifaDePrueba();
        Assert.True(t.RigeEl(new DateOnly(2027, 6, 1)));
        Assert.False(t.RigeEl(new DateOnly(2026, 12, 31)));
        t.Cerrar(new DateOnly(2027, 6, 30));
        Assert.False(t.RigeEl(new DateOnly(2027, 7, 1)));
        Assert.True(t.RigeEl(new DateOnly(2027, 6, 1)));   // cerrada sigue rigiendo las fechas que cubrió

        var borrador = Tarifa.Crear(1, "Borrador", new DateOnly(2027, 1, 1));
        Assert.False(borrador.RigeEl(new DateOnly(2027, 6, 1)));
    }
}
