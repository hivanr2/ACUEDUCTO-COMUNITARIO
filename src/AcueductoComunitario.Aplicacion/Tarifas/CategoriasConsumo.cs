using System.Text.RegularExpressions;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Comun;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Tarifas;

// Categorías de consumo (las 8 portadas, configurables). Se guardan como lista completa: la pantalla
// edita la tabla entera y aquí se comprueba que cubra desde 0 sin huecos, con el último rango abierto.

public sealed record CategoriaConsumoEntrada(int? Id, string Nombre, decimal M3Desde, decimal? M3Hasta, string Color);

public static class ReglasCategoriasConsumo
{
    private static readonly Regex ColorHex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    /// <summary>Misma forma que Tarifa.ValidarRangos: contiguas desde 0, sin solapes, la última abierta.</summary>
    public static void Validar(IReadOnlyList<CategoriaConsumoEntrada> categorias)
    {
        if (categorias.Count == 0) throw new ExcepcionDominio("Debe haber al menos una categoría de consumo.");
        foreach (var c in categorias)
        {
            if (string.IsNullOrWhiteSpace(c.Nombre)) throw new ExcepcionDominio("Toda categoría necesita nombre.");
            if (!ColorHex.IsMatch(c.Color)) throw new ExcepcionDominio($"El color de «{c.Nombre}» debe ser hexadecimal (#RRGGBB).");
            if (c.M3Desde < 0) throw new ExcepcionDominio($"«{c.Nombre}» no puede empezar en un valor negativo.");
        }
        if (categorias.Select(c => c.Nombre.Trim().ToUpperInvariant()).Distinct().Count() != categorias.Count)
            throw new ExcepcionDominio("Hay dos categorías con el mismo nombre.");

        var ordenadas = categorias.OrderBy(c => c.M3Desde).ToList();
        if (ordenadas[0].M3Desde != 0) throw new ExcepcionDominio("La primera categoría debe empezar en 0 m³.");
        for (var i = 0; i < ordenadas.Count; i++)
        {
            var c = ordenadas[i];
            var esUltima = i == ordenadas.Count - 1;
            if (esUltima)
            {
                if (c.M3Hasta is not null) throw new ExcepcionDominio("La última categoría debe quedar abierta (sin m³ hasta).");
            }
            else
            {
                if (c.M3Hasta is null) throw new ExcepcionDominio("Solo la última categoría puede quedar abierta.");
                if (c.M3Hasta <= c.M3Desde) throw new ExcepcionDominio($"«{c.Nombre}» debe terminar después de donde empieza.");
                if (ordenadas[i + 1].M3Desde != c.M3Hasta)
                    throw new ExcepcionDominio($"Hay un hueco o un solape entre {c.M3Hasta} y {ordenadas[i + 1].M3Desde} m³.");
            }
        }
    }

    /// <summary>La categoría en la que cae un consumo: [Desde, Hasta).</summary>
    public static CategoriaConsumo? Clasificar(IEnumerable<CategoriaConsumo> categorias, decimal m3) =>
        categorias.OrderBy(c => c.M3Desde).LastOrDefault(c => m3 >= c.M3Desde && (c.M3Hasta is null || m3 < c.M3Hasta));
}

public sealed record ListarCategoriasConsumo : IConsulta<IReadOnlyList<CategoriaConsumoDto>>;

public sealed class ListarCategoriasConsumoManejador(IUnidadDeTrabajo udt)
    : IManejadorConsulta<ListarCategoriasConsumo, IReadOnlyList<CategoriaConsumoDto>>
{
    public async Task<IReadOnlyList<CategoriaConsumoDto>> ManejarAsync(ListarCategoriasConsumo consulta, CancellationToken ct) =>
        (await udt.CategoriasConsumo.ToListAsync(ct))
        .OrderBy(c => c.M3Desde)   // en memoria: SQLite (pruebas) no ordena por decimal en SQL
        .Select(c => new CategoriaConsumoDto(c.Id, c.Nombre, c.M3Desde, c.M3Hasta, c.Color, c.Orden)).ToList();
}

/// <summary>
/// Guarda la lista completa: actualiza las que traen Id, crea las nuevas y retira las que ya no vienen,
/// salvo que alguna de éstas ya haya clasificado consumos (entonces se dice y no se guarda nada).
/// </summary>
public sealed record GuardarCategoriasConsumo(IReadOnlyList<CategoriaConsumoEntrada> Categorias) : IComando<ResultadoDto>;

public sealed class GuardarCategoriasConsumoManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<GuardarCategoriasConsumo, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(GuardarCategoriasConsumo comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        try { ReglasCategoriasConsumo.Validar(comando.Categorias); }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }

        var existentes = await udt.CategoriasConsumo.ToListAsync(ct);
        var idsQueVienen = comando.Categorias.Where(c => c.Id is int).Select(c => c.Id!.Value).ToHashSet();

        var sobrantes = existentes.Where(e => !idsQueVienen.Contains(e.Id)).ToList();
        foreach (var s in sobrantes)
        {
            if (await udt.Consumos.AnyAsync(x => x.CategoriaConsumoId == s.Id, ct))
                return ResultadoDto.Error($"«{s.Nombre}» ya clasificó consumos: cámbiele el rango en vez de quitarla.");
            udt.Eliminar(s);
        }

        var orden = 1;
        foreach (var entrada in comando.Categorias.OrderBy(c => c.M3Desde))
        {
            var existente = entrada.Id is int id ? existentes.FirstOrDefault(e => e.Id == id) : null;
            if (existente is null)
            {
                if (entrada.Id is not null) return ResultadoDto.Error("Una de las categorías ya no existe; recargue la lista.");
                udt.Agregar(new CategoriaConsumo
                {
                    AcueductoId = acueductoId, Nombre = entrada.Nombre.Trim(), M3Desde = entrada.M3Desde, M3Hasta = entrada.M3Hasta,
                    Color = entrada.Color.ToUpperInvariant(), Orden = orden++
                });
            }
            else
            {
                existente.Nombre = entrada.Nombre.Trim();
                existente.M3Desde = entrada.M3Desde;
                existente.M3Hasta = entrada.M3Hasta;
                existente.Color = entrada.Color.ToUpperInvariant();
                existente.Orden = orden++;
            }
        }

        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok();
    }
}
