using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Recaudo;
using AcueductoComunitario.Dominio.Tarifas;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Acueductos;

/// <summary>
/// Lo que todo acueducto tiene desde que nace: los conceptos del sistema, las ocho categorías de
/// consumo y los medios de pago básicos. Idempotente: agrega solo lo que falte, así se puede volver a
/// correr sobre un acueducto viejo cuando el sistema estrena un concepto nuevo.
/// Escribe con el AcueductoId explícito porque corre justo después de crear el acueducto, cuando el
/// contexto todavía no lo tiene fijado (la petición que lo crea es del proveedor o de la instalación).
/// </summary>
public sealed record SembrarCatalogos(int AcueductoId) : IComando<int>;

public sealed class SembrarCatalogosManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<SembrarCatalogos, int>
{
    public async Task<int> ManejarAsync(SembrarCatalogos comando, CancellationToken ct)
    {
        var id = comando.AcueductoId;
        // El interceptor de escritura exige que el acueducto en contexto sea el de las filas: se fija
        // aquí (el proveedor puede cambiar de acueducto; una instalación recién creada no tiene ninguno).
        if (actual.AcueductoId != id) actual.Fijar(id, actual.EsProveedor);
        // El filtro global solo deja ver el acueducto actual; para sembrar otro se consulta sin filtro.
        var conceptos = await udt.Conceptos.IgnoreQueryFilters().Where(c => c.AcueductoId == id).Select(c => c.Codigo).ToListAsync(ct);
        var hayCategorias = await udt.CategoriasConsumo.IgnoreQueryFilters().AnyAsync(c => c.AcueductoId == id, ct);
        var medios = await udt.MediosPago.IgnoreQueryFilters().Where(m => m.AcueductoId == id).Select(m => m.Nombre).ToListAsync(ct);

        var agregados = 0;
        foreach (var (codigo, nombre, generaInteres) in Concepto.Codigos.DelSistema)
        {
            if (conceptos.Contains(codigo)) continue;
            udt.Agregar(new Concepto { AcueductoId = id, Codigo = codigo, Nombre = nombre, GeneraInteres = generaInteres, EsDelSistema = true });
            agregados++;
        }

        if (!hayCategorias)
        {
            var orden = 1;
            foreach (var (nombre, desde, hasta, color) in CategoriaConsumo.PorDefecto)
            {
                udt.Agregar(new CategoriaConsumo { AcueductoId = id, Nombre = nombre, M3Desde = desde, M3Hasta = hasta, Color = color, Orden = orden++ });
                agregados++;
            }
        }

        foreach (var (nombre, tipo, exige) in MedioPago.PorDefecto)
        {
            if (medios.Contains(nombre)) continue;
            udt.Agregar(new MedioPago { AcueductoId = id, Nombre = nombre, Tipo = tipo, ExigeComprobante = exige });
            agregados++;
        }

        // Todo o nada: Api, Web y Trabajos pueden sembrar a la vez tras una migración; el que pierda la
        // carrera falla entero en el índice único y quien llama lo trata como "ya lo hizo otro".
        if (agregados > 0) await udt.EjecutarEnTransaccionAsync(async ctx => await udt.GuardarAsync(ctx), ct);
        return agregados;
    }
}
