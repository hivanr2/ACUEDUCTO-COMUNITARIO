namespace AcueductoComunitario.Dominio.Comun;

/// <summary>Regla de negocio violada. El mensaje es apto para mostrarse al usuario.</summary>
public class ExcepcionDominio(string mensaje) : Exception(mensaje);

/// <summary>Intento de leer o escribir datos de otro acueducto.</summary>
public sealed class ExcepcionAislamiento(string mensaje) : ExcepcionDominio(mensaje);
