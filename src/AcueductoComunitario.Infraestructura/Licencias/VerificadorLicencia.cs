using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AcueductoComunitario.Dominio.Acueductos;

namespace AcueductoComunitario.Infraestructura.Licencias;

/// <summary>Contenido del archivo de licencia JSON de una instalación local.</summary>
public sealed record ArchivoLicencia(string CodigoAcueducto, PlanLicencia Plan, DateOnly VigenteDesde, DateOnly VigenteHasta, int? MaximoSuscriptores, string Firma);

/// <summary>
/// Firma y verifica licencias con RSA. La clave privada vive solo con el proveedor; la pública
/// se compila en el instalador. Vencida la licencia, el sistema queda en solo consulta.
/// </summary>
public static class VerificadorLicencia
{
    private static string Contenido(string codigo, PlanLicencia plan, DateOnly desde, DateOnly hasta, int? maximo) =>
        $"{codigo}|{(int)plan}|{desde:yyyy-MM-dd}|{hasta:yyyy-MM-dd}|{maximo}";

    public static ArchivoLicencia Firmar(RSA clavePrivada, string codigo, PlanLicencia plan, DateOnly desde, DateOnly hasta, int? maximo)
    {
        var datos = Encoding.UTF8.GetBytes(Contenido(codigo, plan, desde, hasta, maximo));
        var firma = clavePrivada.SignData(datos, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return new ArchivoLicencia(codigo, plan, desde, hasta, maximo, Convert.ToBase64String(firma));
    }

    public static bool Verificar(RSA clavePublica, ArchivoLicencia licencia)
    {
        var datos = Encoding.UTF8.GetBytes(Contenido(licencia.CodigoAcueducto, licencia.Plan, licencia.VigenteDesde, licencia.VigenteHasta, licencia.MaximoSuscriptores));
        try
        {
            return clavePublica.VerifyData(datos, Convert.FromBase64String(licencia.Firma), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static string Serializar(ArchivoLicencia licencia) => JsonSerializer.Serialize(licencia, new JsonSerializerOptions { WriteIndented = true });

    public static ArchivoLicencia? Leer(string json) => JsonSerializer.Deserialize<ArchivoLicencia>(json);
}
