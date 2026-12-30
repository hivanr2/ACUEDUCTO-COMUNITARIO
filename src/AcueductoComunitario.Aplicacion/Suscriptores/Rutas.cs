using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Suscriptores;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Suscriptores;

// ─── Crear / editar / estado ───────────────────────────────────────────────────

public sealed record CrearRuta(string Nombre, string? LectorUsuarioId) : IComando<ResultadoDto>;

public sealed class CrearRutaValidador : AbstractValidator<CrearRuta>
{
    public CrearRutaValidador()
    {
        RuleFor(c => c.Nombre).NotEmpty().WithMessage("La ruta necesita nombre.").MaximumLength(100);
        RuleFor(c => c.LectorUsuarioId).MaximumLength(450);
    }
}

public sealed class CrearRutaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<CrearRuta> validador)
    : IManejadorComando<CrearRuta, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearRuta comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var nombre = comando.Nombre.Trim();
        if (await udt.Rutas.AnyAsync(r => r.Nombre == nombre, ct))
            return ResultadoDto.Error($"Ya existe una ruta llamada «{nombre}».");

        var ruta = new Ruta { AcueductoId = acueductoId, Nombre = nombre, LectorUsuarioId = Limpiar(comando.LectorUsuarioId) };
        udt.Agregar(ruta);
        try
        {
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(ruta.Id);
        }
        catch (DbUpdateException) { return ResultadoDto.Error($"Ya existe una ruta llamada «{nombre}»."); }
    }

    internal static string? Limpiar(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}

public sealed record EditarRuta(int Id, string Nombre, string? LectorUsuarioId) : IComando<ResultadoDto>;

public sealed class EditarRutaValidador : AbstractValidator<EditarRuta>
{
    public EditarRutaValidador()
    {
        RuleFor(c => c.Id).GreaterThan(0);
        RuleFor(c => c.Nombre).NotEmpty().WithMessage("La ruta necesita nombre.").MaximumLength(100);
        RuleFor(c => c.LectorUsuarioId).MaximumLength(450);
    }
}

public sealed class EditarRutaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<EditarRuta> validador)
    : IManejadorComando<EditarRuta, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EditarRuta comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var ruta = await udt.Rutas.FirstOrDefaultAsync(r => r.Id == comando.Id, ct);
        if (ruta is null) return ResultadoDto.Error("La ruta no existe.");

        var nombre = comando.Nombre.Trim();
        if (await udt.Rutas.AnyAsync(r => r.Nombre == nombre && r.Id != comando.Id, ct))
            return ResultadoDto.Error($"Ya existe otra ruta llamada «{nombre}».");

        ruta.Nombre = nombre;
        ruta.LectorUsuarioId = CrearRutaManejador.Limpiar(comando.LectorUsuarioId);
        try
        {
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(ruta.Id);
        }
        catch (DbUpdateException) { return ResultadoDto.Error($"Ya existe otra ruta llamada «{nombre}»."); }
    }
}

/// <summary>Una ruta con predios asignados no se inactiva: primero se reasignan.</summary>
public sealed record CambiarEstadoRuta(int Id, bool Activa) : IComando<ResultadoDto>;

public sealed class CambiarEstadoRutaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<CambiarEstadoRuta, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CambiarEstadoRuta comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);

        var ruta = await udt.Rutas.FirstOrDefaultAsync(r => r.Id == comando.Id, ct);
        if (ruta is null) return ResultadoDto.Error("La ruta no existe.");

        if (!comando.Activa)
        {
            var predios = await udt.Predios.CountAsync(p => p.RutaId == comando.Id && p.Estado != EstadoPredio.Retirado, ct);
            if (predios > 0) return ResultadoDto.Error($"La ruta tiene {predios} predio(s); pásalos a otra ruta antes de inactivarla.");
        }

        ruta.Activa = comando.Activa;
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(ruta.Id);
    }
}

// ─── Orden de los predios ──────────────────────────────────────────────────────

/// <summary>
/// Escribe OrdenEnRuta según la posición en la lista recibida (1, 2, 3…). Los predios de la ruta que no
/// vengan en la lista se dejan al final, en su orden actual, para que un envío parcial no deje huecos.
/// </summary>
public sealed record ReordenarPrediosDeRuta(int RutaId, IReadOnlyList<int> PrediosEnOrden) : IComando<ResultadoDto>;

public sealed class ReordenarPrediosDeRutaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<ReordenarPrediosDeRuta, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(ReordenarPrediosDeRuta comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);
        if (!await udt.Rutas.AnyAsync(r => r.Id == comando.RutaId, ct)) return ResultadoDto.Error("La ruta no existe.");
        if (comando.PrediosEnOrden.Distinct().Count() != comando.PrediosEnOrden.Count)
            return ResultadoDto.Error("La lista trae un predio repetido.");

        var predios = await udt.Predios.Where(p => p.RutaId == comando.RutaId).ToListAsync(ct);
        var porId = predios.ToDictionary(p => p.Id);
        var ajenos = comando.PrediosEnOrden.Where(id => !porId.ContainsKey(id)).ToList();
        if (ajenos.Count > 0) return ResultadoDto.Error($"Hay {ajenos.Count} predio(s) que no pertenecen a esta ruta.");

        var orden = 1;
        foreach (var id in comando.PrediosEnOrden) porId[id].OrdenEnRuta = orden++;
        foreach (var p in predios.Where(p => !comando.PrediosEnOrden.Contains(p.Id)).OrderBy(p => p.OrdenEnRuta).ThenBy(p => p.Codigo))
            p.OrdenEnRuta = orden++;

        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(comando.RutaId);
    }
}

// ─── Consultas ─────────────────────────────────────────────────────────────────

public sealed record ListarRutas(bool SoloActivas = false) : IConsulta<IReadOnlyList<RutaDto>>;

public sealed class ListarRutasManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ListarRutas, IReadOnlyList<RutaDto>>
{
    public async Task<IReadOnlyList<RutaDto>> ManejarAsync(ListarRutas consulta, CancellationToken ct)
    {
        var query = udt.Rutas.AsQueryable();
        if (consulta.SoloActivas) query = query.Where(r => r.Activa);
        return await query.OrderBy(r => r.Nombre)
            .Select(r => new RutaDto(r.Id, r.Nombre, r.LectorUsuarioId, r.Activa,
                udt.Predios.Count(p => p.RutaId == r.Id && p.Estado != EstadoPredio.Retirado)))
            .ToListAsync(ct);
    }
}

/// <summary>Los predios de la ruta en el orden en que se recorren.</summary>
public sealed record PrediosDeRuta(int RutaId) : IConsulta<IReadOnlyList<PredioEnRutaDto>>;

public sealed class PrediosDeRutaManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<PrediosDeRuta, IReadOnlyList<PredioEnRutaDto>>
{
    public async Task<IReadOnlyList<PredioEnRutaDto>> ManejarAsync(PrediosDeRuta consulta, CancellationToken ct) =>
        await (from p in udt.Predios
               join s in udt.Suscriptores on p.SuscriptorId equals s.Id
               where p.RutaId == consulta.RutaId && p.Estado != EstadoPredio.Retirado
               orderby p.OrdenEnRuta, p.Codigo
               select new PredioEnRutaDto(p.Id, p.Codigo, p.Direccion, s.Nombre, p.OrdenEnRuta,
                   (from pm in udt.PrediosMedidores
                    join m in udt.Medidores on pm.MedidorId equals m.Id
                    where pm.PredioId == p.Id && pm.Hasta == null
                    select m.Serial).FirstOrDefault()))
            .ToListAsync(ct);
}
