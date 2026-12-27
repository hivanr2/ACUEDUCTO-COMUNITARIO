using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Pruebas.Aislamiento;

/// <summary>
/// Puerta de salida de la fase 0: dos acueductos aislados. Ninguna consulta ni escritura
/// de uno alcanza los datos del otro.
/// </summary>
public sealed class PruebasAislamiento : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly int _tobia;
    private readonly int _otro;

    public PruebasAislamiento()
    {
        using var db = _base.Crear(new AcueductoActual());
        var tobia = Acueducto.Crear("Acueducto Comunitario JAC Tobía Chica", "tobia-chica");
        var otro = Acueducto.Crear("Acueducto de prueba", "otro");
        db.AddRange(tobia, otro);
        db.SaveChanges();
        _tobia = tobia.Id;
        _otro = otro.Id;

        using var dbTobia = _base.CrearPara(_tobia);
        dbTobia.Add(new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "Política Tobía" });
        dbTobia.Add(AutorizacionDatos.Registrar(_tobia, "1001", "Titular Tobía", TipoAutorizacion.Firmada, new DateOnly(2026, 12, 1), "1.0", null));
        dbTobia.SaveChanges();

        using var dbOtro = _base.CrearPara(_otro);
        dbOtro.Add(new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "Política otro" });
        dbOtro.Add(AutorizacionDatos.Registrar(_otro, "2002", "Titular otro", TipoAutorizacion.Firmada, new DateOnly(2026, 12, 1), "1.0", null));
        dbOtro.SaveChanges();
    }

    [Fact]
    public void Cada_acueducto_solo_ve_sus_filas()
    {
        using var dbTobia = _base.CrearPara(_tobia);
        using var dbOtro = _base.CrearPara(_otro);

        Assert.Equal(["1001"], dbTobia.AutorizacionesDatosSet.Select(a => a.DocumentoTitular).ToList());
        Assert.Equal(["2002"], dbOtro.AutorizacionesDatosSet.Select(a => a.DocumentoTitular).ToList());
        Assert.Single(dbTobia.PoliticasTratamientoSet);
        Assert.Single(dbOtro.PoliticasTratamientoSet);
    }

    [Fact]
    public void Sin_acueducto_en_contexto_no_se_ve_nada()
    {
        using var db = _base.Crear(new AcueductoActual());
        Assert.Empty(db.AutorizacionesDatosSet);
        Assert.Equal(2, db.AcueductosSet.Count()); // las globales sí
    }

    [Fact]
    public void Insertar_asigna_el_acueducto_actual_aunque_venga_otro()
    {
        using var dbTobia = _base.CrearPara(_tobia);
        var ajena = AutorizacionDatos.Registrar(_otro, "3003", "Colado", TipoAutorizacion.Firmada, new DateOnly(2026, 12, 2), "1.0", null);
        dbTobia.Add(ajena);

        Assert.Throws<ExcepcionAislamiento>(() => dbTobia.SaveChanges());
    }

    [Fact]
    public void Insertar_sin_acueducto_fijado_se_rechaza()
    {
        using var db = _base.Crear(new AcueductoActual());
        db.Add(new PoliticaTratamiento { VersionPolitica = "9", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "x" });
        Assert.Throws<ExcepcionAislamiento>(() => db.SaveChanges());
    }

    [Fact]
    public void Modificar_una_fila_ajena_se_rechaza()
    {
        using var dbOtro = _base.CrearPara(_otro);
        var ajena = dbOtro.AutorizacionesDatosSet.IgnoreQueryFilters().Single(a => a.DocumentoTitular == "1001");
        ajena.NombreTitular = "Alterado";

        Assert.Throws<ExcepcionAislamiento>(() => dbOtro.SaveChanges());
    }

    [Fact]
    public void Eliminar_una_fila_ajena_se_rechaza()
    {
        using var dbOtro = _base.CrearPara(_otro);
        var ajena = dbOtro.AutorizacionesDatosSet.IgnoreQueryFilters().Single(a => a.DocumentoTitular == "1001");
        dbOtro.Remove(ajena);

        Assert.Throws<ExcepcionAislamiento>(() => dbOtro.SaveChanges());
    }

    [Fact]
    public void Cambiar_el_AcueductoId_de_una_fila_propia_se_rechaza()
    {
        using var dbTobia = _base.CrearPara(_tobia);
        var propia = dbTobia.AutorizacionesDatosSet.Single();
        propia.AcueductoId = _otro;

        Assert.Throws<ExcepcionAislamiento>(() => dbTobia.SaveChanges());
    }

    [Fact]
    public void El_acueducto_de_una_peticion_no_cambia_una_vez_fijado()
    {
        var actual = new AcueductoActual();
        actual.Fijar(_tobia);
        Assert.Throws<InvalidOperationException>(() => actual.Fijar(_otro));
    }

    public void Dispose() => _base.Dispose();
}
