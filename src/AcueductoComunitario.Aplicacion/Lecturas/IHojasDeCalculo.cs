namespace AcueductoComunitario.Aplicacion.Lecturas;

/// <summary>
/// Lee la primera hoja de un libro de Excel como filas de celdas en texto. Los números llegan con punto
/// decimal (cultura invariante) y las fechas como AAAA-MM-DD, para que el que importa no dependa de la
/// cultura del servidor. La implementación (ClosedXML) vive en Infraestructura.
/// </summary>
public interface ILectorDeHojas
{
    IReadOnlyList<IReadOnlyList<string>> LeerPrimeraHoja(byte[] archivo);
}

/// <summary>Escribe un libro de Excel de una hoja: encabezados y filas. Para la plantilla de lecturas.</summary>
public interface IEscritorDeHojas
{
    byte[] Escribir(string nombreHoja, IReadOnlyList<string> encabezados, IReadOnlyList<IReadOnlyList<object?>> filas);
}
