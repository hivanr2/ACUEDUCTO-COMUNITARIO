using System.Security.Cryptography;
using System.Text;
using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Auditoria;

public enum AccionAuditoria
{
    Insercion = 1,
    Modificacion = 2,
    Eliminacion = 3
}

/// <summary>
/// Bitácora inmutable. Cada registro lleva el hash del anterior, así que una fila alterada
/// o borrada rompe la cadena. La tabla solo admite INSERT desde la aplicación.
/// </summary>
public class RegistroAuditoria : IDeAcueducto
{
    public long Id { get; set; }
    public int AcueductoId { get; set; }
    public DateTime FechaUtc { get; set; }
    public string? UsuarioId { get; set; }
    public string Entidad { get; set; } = string.Empty;
    public string EntidadId { get; set; } = string.Empty;
    public AccionAuditoria Accion { get; set; }
    public string? Antes { get; set; }
    public string? Despues { get; set; }
    public string HashAnterior { get; set; } = string.Empty;
    public string Hash { get; set; } = string.Empty;

    public const string HashGenesis = "0000000000000000000000000000000000000000000000000000000000000000";

    public static RegistroAuditoria Crear(
        int acueductoId, string? usuarioId, string entidad, string entidadId,
        AccionAuditoria accion, string? antes, string? despues, string hashAnterior, DateTime fechaUtc)
    {
        var registro = new RegistroAuditoria
        {
            AcueductoId = acueductoId,
            FechaUtc = fechaUtc,
            UsuarioId = usuarioId,
            Entidad = entidad,
            EntidadId = entidadId,
            Accion = accion,
            Antes = antes,
            Despues = despues,
            HashAnterior = hashAnterior
        };
        registro.Hash = registro.CalcularHash();
        return registro;
    }

    public string CalcularHash()
    {
        var contenido = string.Join("|",
            AcueductoId, FechaUtc.ToString("O"), UsuarioId, Entidad, EntidadId, (int)Accion, Antes, Despues, HashAnterior);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contenido))).ToLowerInvariant();
    }

    /// <summary>Verifica que una secuencia de registros (ordenada por Id) no fue alterada.</summary>
    public static bool CadenaIntacta(IEnumerable<RegistroAuditoria> registros)
    {
        var anterior = HashGenesis;
        foreach (var r in registros)
        {
            if (r.HashAnterior != anterior || r.Hash != r.CalcularHash())
                return false;
            anterior = r.Hash;
        }
        return true;
    }
}
