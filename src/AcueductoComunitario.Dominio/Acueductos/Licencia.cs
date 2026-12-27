using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Acueductos;

public enum PlanLicencia
{
    /// <summary>Nube, gratis hasta 20 suscriptores.</summary>
    NubeGratis = 0,
    NubePago = 1,
    Local = 2
}

/// <summary>
/// Licencia de un acueducto. En modo Local viene de un archivo JSON firmado con RSA;
/// en modo Nube la administra el panel del proveedor. Entidad global.
/// </summary>
public class Licencia : Entidad
{
    public const int SuscriptoresPlanGratis = 20;

    public int AcueductoId { get; set; }
    public PlanLicencia Plan { get; set; }
    public DateOnly VigenteDesde { get; set; }
    public DateOnly VigenteHasta { get; set; }

    /// <summary>Límite de suscriptores del plan; null = sin límite.</summary>
    public int? MaximoSuscriptores { get; set; }

    /// <summary>Firma RSA del contenido (solo en modo Local).</summary>
    public string? Firma { get; set; }

    public bool EstaVigente(DateOnly hoy) => hoy >= VigenteDesde && hoy <= VigenteHasta;

    /// <summary>Vencida la licencia, el sistema queda en solo consulta.</summary>
    public bool PermiteEscritura(DateOnly hoy) => EstaVigente(hoy);

    public static Licencia NubeGratisPara(int acueductoId, DateOnly desde) => new()
    {
        AcueductoId = acueductoId,
        Plan = PlanLicencia.NubeGratis,
        VigenteDesde = desde,
        VigenteHasta = DateOnly.MaxValue,
        MaximoSuscriptores = SuscriptoresPlanGratis
    };
}
