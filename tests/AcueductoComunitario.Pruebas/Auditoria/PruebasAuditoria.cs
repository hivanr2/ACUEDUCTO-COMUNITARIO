using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Auditoria;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Infraestructura.Aislamiento;
using AcueductoComunitario.Pruebas.Soporte;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Pruebas.Auditoria;

public sealed class PruebasAuditoria : IDisposable
{
    private readonly BaseDePrueba _base = new();
    private readonly int _acueducto;

    public PruebasAuditoria()
    {
        using var db = _base.Crear(new AcueductoActual());
        var a = Acueducto.Crear("Tobía Chica", "tobia-chica");
        db.Add(a);
        db.SaveChanges();
        _acueducto = a.Id;
    }

    [Fact]
    public void Cada_cambio_deja_un_registro_encadenado()
    {
        using var db = _base.CrearPara(_acueducto, usuario: "tesorero");

        var politica = new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "v1" };
        db.Add(politica);
        db.SaveChanges();

        politica.Texto = "v1 corregida";
        db.SaveChanges();

        db.Remove(politica);
        db.SaveChanges();

        var registros = db.AuditoriaSet.OrderBy(r => r.Id).ToList();
        Assert.Equal(3, registros.Count);
        Assert.Equal([AccionAuditoria.Insercion, AccionAuditoria.Modificacion, AccionAuditoria.Eliminacion], registros.Select(r => r.Accion));
        Assert.All(registros, r => Assert.Equal("tesorero", r.UsuarioId));
        Assert.All(registros, r => Assert.Equal(nameof(PoliticaTratamiento), r.Entidad));
        Assert.Equal(RegistroAuditoria.HashGenesis, registros[0].HashAnterior);
        Assert.Equal(registros[0].Hash, registros[1].HashAnterior);
        Assert.Equal(registros[1].Hash, registros[2].HashAnterior);
        Assert.Contains("\"v1\"", registros[1].Antes);
        Assert.Contains("v1 corregida", registros[1].Despues);
        Assert.Null(registros[2].Despues);
        Assert.True(RegistroAuditoria.CadenaIntacta(registros));
    }

    [Fact]
    public void Un_registro_alterado_rompe_la_cadena()
    {
        using var db = _base.CrearPara(_acueducto);
        db.Add(new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "v1" });
        db.SaveChanges();
        db.Add(new PoliticaTratamiento { VersionPolitica = "2.0", VigenteDesde = new DateOnly(2026, 6, 1), Texto = "v2" });
        db.SaveChanges();

        var registros = db.AuditoriaSet.AsNoTracking().OrderBy(r => r.Id).ToList();
        registros[0].Despues = "{\"manipulado\":true}";

        Assert.False(RegistroAuditoria.CadenaIntacta(registros));
    }

    [Fact]
    public void La_bitacora_no_se_modifica_ni_se_borra_desde_la_aplicacion()
    {
        using var db = _base.CrearPara(_acueducto);
        db.Add(new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "v1" });
        db.SaveChanges();

        var registro = db.AuditoriaSet.Single();
        registro.Despues = "alterado";
        Assert.Throws<ExcepcionDominio>(() => db.SaveChanges());

        db.ChangeTracker.Clear();
        db.Remove(db.AuditoriaSet.Single());
        Assert.Throws<ExcepcionDominio>(() => db.SaveChanges());
    }

    [Fact]
    public void La_bitacora_de_un_acueducto_no_mezcla_la_de_otro()
    {
        int otro;
        using (var global = _base.Crear(new AcueductoActual()))
        {
            var a = Acueducto.Crear("Otro", "otro");
            global.Add(a);
            global.SaveChanges();
            otro = a.Id;
        }

        using var db1 = _base.CrearPara(_acueducto);
        db1.Add(new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "a" });
        db1.SaveChanges();

        using var db2 = _base.CrearPara(otro);
        db2.Add(new PoliticaTratamiento { VersionPolitica = "1.0", VigenteDesde = new DateOnly(2026, 1, 1), Texto = "b" });
        db2.SaveChanges();

        var cadena1 = db1.AuditoriaSet.OrderBy(r => r.Id).ToList();
        var cadena2 = db2.AuditoriaSet.OrderBy(r => r.Id).ToList();
        Assert.Single(cadena1);
        Assert.Single(cadena2);
        Assert.Equal(RegistroAuditoria.HashGenesis, cadena2[0].HashAnterior); // arranca su propia cadena
        Assert.True(RegistroAuditoria.CadenaIntacta(cadena1));
        Assert.True(RegistroAuditoria.CadenaIntacta(cadena2));
    }

    public void Dispose() => _base.Dispose();
}
