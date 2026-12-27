using Microsoft.AspNetCore.Identity;

namespace AcueductoComunitario.Infraestructura.Identidad;

/// <summary>Usuario global de Identity. Su rol en cada acueducto vive en UsuarioAcueducto.</summary>
public class Usuario : IdentityUser
{
    public string NombreCompleto { get; set; } = string.Empty;

    /// <summary>Solo en modo Nube: ve todos los acueductos.</summary>
    public bool EsProveedor { get; set; }

    public bool Activo { get; set; } = true;
}
