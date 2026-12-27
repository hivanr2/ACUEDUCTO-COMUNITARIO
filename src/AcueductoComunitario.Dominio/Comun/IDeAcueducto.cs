namespace AcueductoComunitario.Dominio.Comun;

/// <summary>
/// Toda entidad de negocio pertenece a un acueducto. Las entidades globales
/// (Acueducto, Usuario, UsuarioAcueducto, Permiso, Licencia y catálogos compartidos)
/// no la implementan.
/// </summary>
public interface IDeAcueducto
{
    int AcueductoId { get; set; }
}
