using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Comun;

namespace AcueductoComunitario.Dominio.Ciclo;

public enum EstadoPeriodo
{
    Abierto = 1,
    EnLecturas = 2,
    Facturado = 3,
    Cerrado = 4
}

/// <summary>
/// La planilla: el periodo de consumo que se lee, se factura y se cobra. Bimestral o mensual según el
/// acueducto. Las fechas de pago oportuno, suspensión y mantenimiento son las que ve el suscriptor en la
/// factura y las que usan la cartera y los informes SUI.
/// </summary>
public class Periodo : EntidadDeAcueducto
{
    /// <summary>Consecutivo por acueducto (1, 2, 3…); el nombre se deriva (2027-01, 2027-02).</summary>
    public int Numero { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public DateOnly Inicio { get; set; }
    public DateOnly Fin { get; set; }
    public DateOnly PagoOportuno { get; set; }
    public DateOnly Suspension { get; set; }
    public DateOnly? Mantenimiento { get; set; }
    public EstadoPeriodo Estado { get; set; } = EstadoPeriodo.Abierto;
    public Periodicidad Periodicidad { get; set; } = Periodicidad.Bimestral;

    /// <summary>Meses que cubre: 2 si es bimestral, 1 si es mensual. El Liquidador escala la tarifa con esto.</summary>
    public int Meses => (int)Periodicidad;

    public static Periodo Crear(int acueductoId, int numero, string nombre, DateOnly inicio, DateOnly fin,
        DateOnly pagoOportuno, DateOnly suspension, Periodicidad periodicidad, DateOnly? mantenimiento = null)
    {
        if (numero <= 0) throw new ExcepcionDominio("El número del periodo debe ser positivo.");
        if (string.IsNullOrWhiteSpace(nombre)) throw new ExcepcionDominio("El periodo necesita nombre.");
        if (fin <= inicio) throw new ExcepcionDominio("El periodo debe terminar después de empezar.");
        if (pagoOportuno < fin) throw new ExcepcionDominio("La fecha de pago oportuno va después del fin del periodo.");
        if (suspension < pagoOportuno) throw new ExcepcionDominio("La fecha de suspensión va después del pago oportuno.");

        return new Periodo
        {
            AcueductoId = acueductoId,
            Numero = numero,
            Nombre = nombre.Trim(),
            Inicio = inicio,
            Fin = fin,
            PagoOportuno = pagoOportuno,
            Suspension = suspension,
            Mantenimiento = mantenimiento,
            Periodicidad = periodicidad
        };
    }

    public void IniciarLecturas()
    {
        if (Estado != EstadoPeriodo.Abierto) throw new ExcepcionDominio("Solo un periodo abierto pasa a lecturas.");
        Estado = EstadoPeriodo.EnLecturas;
    }

    public void MarcarFacturado()
    {
        if (Estado is not (EstadoPeriodo.Abierto or EstadoPeriodo.EnLecturas))
            throw new ExcepcionDominio("El periodo ya fue facturado.");
        Estado = EstadoPeriodo.Facturado;
    }

    public void Cerrar()
    {
        if (Estado != EstadoPeriodo.Facturado) throw new ExcepcionDominio("Solo se cierra un periodo facturado.");
        Estado = EstadoPeriodo.Cerrado;
    }
}
