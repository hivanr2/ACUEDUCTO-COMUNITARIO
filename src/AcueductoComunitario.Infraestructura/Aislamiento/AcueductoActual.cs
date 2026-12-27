using AcueductoComunitario.Aplicacion.Comun;

namespace AcueductoComunitario.Infraestructura.Aislamiento;

/// <summary>
/// Implementación por petición (scoped). El middleware o el trabajo en curso lo fija una vez;
/// cambiarlo después dentro de la misma petición está prohibido.
/// </summary>
public sealed class AcueductoActual : IAcueductoActual
{
    public int? AcueductoId { get; private set; }
    public bool EsProveedor { get; private set; }

    public void Fijar(int acueductoId, bool esProveedor = false)
    {
        if (AcueductoId is not null && AcueductoId != acueductoId && !EsProveedor)
            throw new InvalidOperationException("El acueducto de la petición ya fue fijado y no puede cambiar.");
        AcueductoId = acueductoId;
        EsProveedor = esProveedor;
    }
}
