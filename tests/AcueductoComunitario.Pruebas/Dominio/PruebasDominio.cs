using System.Security.Cryptography;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Dominio.Seguridad;
using AcueductoComunitario.Infraestructura.Licencias;

namespace AcueductoComunitario.Pruebas.Dominio;

public sealed class PruebasDominio
{
    [Theory]
    [InlineData("Tobía Chica", "tobia-chica", true)]
    [InlineData("", "x", false)]
    [InlineData("Nombre", "con espacios", false)]
    [InlineData("Nombre", "código", false)]
    public void El_codigo_del_acueducto_solo_admite_letras_digitos_y_guiones(string nombre, string codigo, bool valido)
    {
        if (valido)
            Assert.Equal(codigo, Acueducto.Crear(nombre, codigo).Codigo);
        else
            Assert.Throws<ExcepcionDominio>(() => Acueducto.Crear(nombre, codigo));
    }

    [Fact]
    public void El_plan_gratis_en_nube_admite_hasta_20_suscriptores_y_no_vence()
    {
        var licencia = Licencia.NubeGratisPara(1, new DateOnly(2026, 12, 27));
        Assert.Equal(20, licencia.MaximoSuscriptores);
        Assert.True(licencia.PermiteEscritura(new DateOnly(2099, 1, 1)));
    }

    [Fact]
    public void Una_licencia_vencida_deja_el_sistema_en_solo_consulta()
    {
        var licencia = new Licencia { Plan = PlanLicencia.Local, VigenteDesde = new DateOnly(2026, 1, 1), VigenteHasta = new DateOnly(2026, 12, 31) };
        Assert.True(licencia.PermiteEscritura(new DateOnly(2026, 12, 31)));
        Assert.False(licencia.PermiteEscritura(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void La_licencia_local_se_firma_y_se_verifica_con_RSA()
    {
        using var clave = RSA.Create(2048);
        var firmada = VerificadorLicencia.Firmar(clave, "tobia-chica", PlanLicencia.Local, new DateOnly(2026, 12, 27), new DateOnly(2027, 12, 27), null);

        using var publica = RSA.Create();
        publica.ImportRSAPublicKey(clave.ExportRSAPublicKey(), out _);
        Assert.True(VerificadorLicencia.Verificar(publica, firmada));

        var alterada = firmada with { VigenteHasta = new DateOnly(2099, 1, 1) };
        Assert.False(VerificadorLicencia.Verificar(publica, alterada));

        var leida = VerificadorLicencia.Leer(VerificadorLicencia.Serializar(firmada));
        Assert.Equal(firmada, leida);
    }

    [Fact]
    public void Una_autorizacion_verbal_exige_evidencia()
    {
        Assert.Throws<ExcepcionDominio>(() =>
            AutorizacionDatos.Registrar(1, "1001", "Titular", TipoAutorizacion.Verbal, new DateOnly(2026, 12, 1), "1.0", null));

        var ok = AutorizacionDatos.Registrar(1, "1001", "Titular", TipoAutorizacion.Verbal, new DateOnly(2026, 12, 1), "1.0", "1/autorizaciones/audio.m4a");
        Assert.True(ok.Vigente);
    }

    [Fact]
    public void El_rol_Proveedor_no_se_asigna_por_acueducto()
    {
        Assert.Throws<ExcepcionDominio>(() => UsuarioAcueducto.Crear("u1", 1, Roles.Proveedor));
        Assert.Equal(Roles.Tesorero, UsuarioAcueducto.Crear("u1", 1, Roles.Tesorero).Rol);
    }
}
