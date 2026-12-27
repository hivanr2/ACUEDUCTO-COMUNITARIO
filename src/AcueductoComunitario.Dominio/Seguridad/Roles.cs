namespace AcueductoComunitario.Dominio.Seguridad;

/// <summary>Roles por acueducto. Proveedor existe solo en modo Nube y ve todos los acueductos.</summary>
public static class Roles
{
    public const string Proveedor = "Proveedor";
    public const string Administrador = "Administrador";
    public const string Tesorero = "Tesorero";
    public const string Lector = "Lector";
    public const string Operario = "Operario";
    public const string Consulta = "Consulta";

    public static readonly string[] PorAcueducto = [Administrador, Tesorero, Lector, Operario, Consulta];
    public static readonly string[] Todos = [Proveedor, .. PorAcueducto];
}

/// <summary>Acciones sobre un recurso para los permisos recurso × acción.</summary>
public static class Acciones
{
    public const string Ver = "ver";
    public const string Crear = "crear";
    public const string Editar = "editar";
    public const string Eliminar = "eliminar";
    public const string Aprobar = "aprobar";
    public const string Imprimir = "imprimir";

    public static readonly string[] Todas = [Ver, Crear, Editar, Eliminar, Aprobar, Imprimir];
}
