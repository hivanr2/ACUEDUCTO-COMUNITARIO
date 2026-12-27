namespace AcueductoComunitario.Dominio.Comun;

/// <summary>Base de toda entidad: clave entera y control de concurrencia.</summary>
public abstract class Entidad
{
    public int Id { get; set; }

    /// <summary>Columna rowversion de SQL Server; EF Core la usa como token de concurrencia.</summary>
    public byte[]? Version { get; set; }
}

/// <summary>Entidad que pertenece a un acueducto.</summary>
public abstract class EntidadDeAcueducto : Entidad, IDeAcueducto
{
    public int AcueductoId { get; set; }
}
