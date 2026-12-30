using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;

namespace AcueductoComunitario.Dominio.Tarifas;

public enum EstadoTarifa
{
    Borrador = 1,
    Vigente = 2,
    Cerrada = 3
}

public enum TipoRango
{
    Basico = 1,
    Complementario = 2,
    Suntuario = 3
}

public enum TipoAjusteTarifa
{
    Subsidio = 1,
    Contribucion = 2
}

/// <summary>
/// Una versión de la tarifa, con vigencia por fecha. Los valores se declaran POR MES (cargo fijo mensual
/// y rangos en m³ por mes, como los fija la CRA); el Liquidador los escala a los meses del periodo. Una
/// sola versión es vigente para una fecha dada. La factura guarda una copia completa (TarifaAplicada):
/// una tarifa nueva nunca cambia una factura emitida.
/// </summary>
public class Tarifa : EntidadDeAcueducto
{
    public string Nombre { get; set; } = string.Empty;
    public DateOnly VigenteDesde { get; set; }
    public DateOnly? VigenteHasta { get; set; }
    public EstadoTarifa Estado { get; set; } = EstadoTarifa.Borrador;

    /// <summary>Tasa mensual de interés de mora sobre saldos vencidos (0,02 = 2 %). 0 si el acueducto no cobra.</summary>
    public decimal TasaInteresMoraMensual { get; set; }

    public List<TarifaCargoFijo> CargosFijos { get; set; } = [];
    public List<TarifaRango> Rangos { get; set; } = [];
    public List<TarifaSubsidio> Subsidios { get; set; } = [];

    /// <summary>
    /// Si esta versión rige una fecha: la vigente, o una ya cerrada cuyo rango la cubra (facturar en enero el
    /// periodo que terminó en diciembre usa la versión de diciembre). Un borrador no rige nunca.
    /// </summary>
    public bool RigeEl(DateOnly fecha) =>
        Estado != EstadoTarifa.Borrador && fecha >= VigenteDesde && (VigenteHasta is null || fecha <= VigenteHasta);

    public static Tarifa Crear(int acueductoId, string nombre, DateOnly vigenteDesde)
    {
        if (string.IsNullOrWhiteSpace(nombre))
            throw new ExcepcionDominio("La tarifa necesita nombre.");
        return new Tarifa { AcueductoId = acueductoId, Nombre = nombre.Trim(), VigenteDesde = vigenteDesde };
    }

    /// <summary>Pasa a Vigente. Exige al menos un cargo fijo y rangos contiguos desde 0.</summary>
    public void PonerVigente()
    {
        if (Estado == EstadoTarifa.Cerrada) throw new ExcepcionDominio("Una tarifa cerrada no vuelve a estar vigente.");
        if (CargosFijos.Count == 0) throw new ExcepcionDominio("La tarifa necesita al menos un cargo fijo.");
        ValidarRangos(Rangos);
        Estado = EstadoTarifa.Vigente;
    }

    /// <summary>Cierra la versión el día anterior a la entrada de la siguiente.</summary>
    public void Cerrar(DateOnly hasta)
    {
        if (hasta < VigenteDesde) throw new ExcepcionDominio("La tarifa no puede cerrarse antes de su inicio.");
        VigenteHasta = hasta;
        Estado = EstadoTarifa.Cerrada;
    }

    /// <summary>Los rangos deben cubrir desde 0 sin huecos ni solapes, y el último queda abierto (Hasta null).</summary>
    public static void ValidarRangos(IReadOnlyCollection<TarifaRango> rangos)
    {
        if (rangos.Count == 0) throw new ExcepcionDominio("La tarifa necesita al menos un rango de consumo.");
        var ordenados = rangos.OrderBy(r => r.M3Desde).ToList();
        if (ordenados[0].M3Desde != 0) throw new ExcepcionDominio("El primer rango debe empezar en 0 m³.");
        for (var i = 0; i < ordenados.Count; i++)
        {
            var r = ordenados[i];
            if (r.ValorM3 < 0) throw new ExcepcionDominio("El valor por m³ no puede ser negativo.");
            var esUltimo = i == ordenados.Count - 1;
            if (esUltimo)
            {
                if (r.M3Hasta is not null) throw new ExcepcionDominio("El último rango debe quedar abierto (sin m³ hasta).");
            }
            else
            {
                if (r.M3Hasta is null) throw new ExcepcionDominio("Solo el último rango puede quedar abierto.");
                if (r.M3Hasta <= r.M3Desde) throw new ExcepcionDominio("Un rango debe terminar después de donde empieza.");
                if (ordenados[i + 1].M3Desde != r.M3Hasta)
                    throw new ExcepcionDominio($"Hay un hueco o un solape entre {r.M3Hasta} y {ordenados[i + 1].M3Desde} m³.");
            }
        }
    }
}

/// <summary>Cargo fijo mensual por estrato y categoría de uso.</summary>
public class TarifaCargoFijo : EntidadDeAcueducto
{
    public int TarifaId { get; set; }
    public int Estrato { get; set; }
    public CategoriaUso CategoriaUso { get; set; }
    public decimal Valor { get; set; }
}

/// <summary>Rango de consumo mensual: [M3Desde, M3Hasta) y su valor por m³. El último rango no tiene M3Hasta.</summary>
public class TarifaRango : EntidadDeAcueducto
{
    public int TarifaId { get; set; }
    public TipoRango Tipo { get; set; }
    public decimal M3Desde { get; set; }
    public decimal? M3Hasta { get; set; }
    public decimal ValorM3 { get; set; }
}

/// <summary>
/// Subsidio (estratos 1 a 3) o contribución (5, 6 y no residenciales) por estrato y categoría.
/// El subsidio aplica al cargo fijo y al consumo básico; la contribución, a todo el servicio.
/// </summary>
public class TarifaSubsidio : EntidadDeAcueducto
{
    public int TarifaId { get; set; }
    public int Estrato { get; set; }
    public CategoriaUso CategoriaUso { get; set; }
    public TipoAjusteTarifa Tipo { get; set; }
    /// <summary>Porcentaje positivo (0,70 = 70 %).</summary>
    public decimal Porcentaje { get; set; }
}

/// <summary>
/// Concepto que puede ir en una factura. Los del sistema (cargo fijo, consumo, subsidio…) llevan código
/// fijo y no se borran; los demás los define el acueducto (reconexión, matrícula, cuota de acuerdo).
/// </summary>
public class Concepto : EntidadDeAcueducto
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    /// <summary>Cuenta del PUC a la que se lleva (fase 5).</summary>
    public string? CuentaPuc { get; set; }
    /// <summary>Si el saldo de este concepto genera interés de mora.</summary>
    public bool GeneraInteres { get; set; } = true;
    public bool EsDelSistema { get; set; }
    public bool Activo { get; set; } = true;

    public static class Codigos
    {
        public const string CargoFijo = "CARGO_FIJO";
        public const string ConsumoBasico = "CONSUMO_BASICO";
        public const string ConsumoComplementario = "CONSUMO_COMPLEMENTARIO";
        public const string ConsumoSuntuario = "CONSUMO_SUNTUARIO";
        public const string Subsidio = "SUBSIDIO";
        public const string Contribucion = "CONTRIBUCION";
        public const string SaldoAnterior = "SALDO_ANTERIOR";
        public const string InteresMora = "INTERES_MORA";
        public const string Reconexion = "RECONEXION";
        public const string Matricula = "MATRICULA";
        public const string CuotaAcuerdo = "CUOTA_ACUERDO";
        public const string Ajuste = "AJUSTE";

        /// <summary>Los que todo acueducto tiene desde que nace: (código, nombre, genera interés).</summary>
        public static readonly (string Codigo, string Nombre, bool GeneraInteres)[] DelSistema =
        [
            (CargoFijo, "Cargo fijo", true),
            (ConsumoBasico, "Consumo básico", true),
            (ConsumoComplementario, "Consumo complementario", true),
            (ConsumoSuntuario, "Consumo suntuario", true),
            (Subsidio, "Subsidio", false),
            (Contribucion, "Contribución", true),
            (SaldoAnterior, "Saldo anterior", true),
            (InteresMora, "Interés de mora", false),
            (Reconexion, "Reconexión", true),
            (Matricula, "Matrícula", true),
            (CuotaAcuerdo, "Cuota de acuerdo de pago", false),
            (Ajuste, "Ajuste", false)
        ];
    }
}
