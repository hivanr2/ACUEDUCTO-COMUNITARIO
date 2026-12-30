using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Suscriptores;

// ─── Crear ─────────────────────────────────────────────────────────────────────

public sealed record CrearPredio(
    string Codigo, int SuscriptorId, string Direccion, string? Sector, int Estrato, CategoriaUso CategoriaUso,
    decimal? Latitud, decimal? Longitud, int? RutaId, int OrdenEnRuta)
    : IComando<ResultadoDto>;

public sealed class CrearPredioValidador : AbstractValidator<CrearPredio>
{
    public CrearPredioValidador()
    {
        RuleFor(c => c.Codigo).NotEmpty().WithMessage("El código del predio es obligatorio.").MaximumLength(30);
        RuleFor(c => c.SuscriptorId).GreaterThan(0).WithMessage("El predio necesita un suscriptor.");
        RuleFor(c => c.Direccion).NotEmpty().WithMessage("La dirección es obligatoria.").MaximumLength(200);
        RuleFor(c => c.Sector).MaximumLength(100);
        RuleFor(c => c.Estrato).InclusiveBetween(0, 6).WithMessage("El estrato va de 0 a 6.");
        RuleFor(c => c.Latitud).InclusiveBetween(-90, 90).When(c => c.Latitud is not null);
        RuleFor(c => c.Longitud).InclusiveBetween(-180, 180).When(c => c.Longitud is not null);
        RuleFor(c => c.OrdenEnRuta).GreaterThanOrEqualTo(0);
    }
}

public sealed class CrearPredioManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<CrearPredio> validador)
    : IManejadorComando<CrearPredio, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearPredio comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var codigo = comando.Codigo.Trim().ToUpperInvariant();
        if (await udt.Predios.AnyAsync(p => p.Codigo == codigo, ct))
            return ResultadoDto.Error($"Ya existe un predio con el código {codigo}.");
        if (!await udt.Suscriptores.AnyAsync(s => s.Id == comando.SuscriptorId && s.Activo, ct))
            return ResultadoDto.Error("El suscriptor no existe o está inactivo.");
        if (comando.RutaId is int rutaId && !await udt.Rutas.AnyAsync(r => r.Id == rutaId, ct))
            return ResultadoDto.Error("La ruta no existe.");

        try
        {
            var predio = Predio.Crear(acueductoId, codigo, comando.SuscriptorId, comando.Direccion, comando.Estrato, comando.CategoriaUso, comando.Sector);
            predio.Latitud = comando.Latitud;
            predio.Longitud = comando.Longitud;
            predio.RutaId = comando.RutaId;
            predio.OrdenEnRuta = comando.RutaId is null ? 0 : await OrdenEnRutaAsync(udt, comando.RutaId.Value, comando.OrdenEnRuta, ct);
            udt.Agregar(predio);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(predio.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
        catch (DbUpdateException) { return ResultadoDto.Error($"Ya existe un predio con el código {codigo}."); }
    }

    /// <summary>Orden pedido, o el siguiente al último de la ruta si viene en 0.</summary>
    internal static async Task<int> OrdenEnRutaAsync(IUnidadDeTrabajo udt, int rutaId, int ordenPedido, CancellationToken ct)
    {
        if (ordenPedido > 0) return ordenPedido;
        var ultimo = await udt.Predios.Where(p => p.RutaId == rutaId).MaxAsync(p => (int?)p.OrdenEnRuta, ct) ?? 0;
        return ultimo + 1;
    }
}

// ─── Editar ────────────────────────────────────────────────────────────────────

public sealed record EditarPredio(
    int Id, string Codigo, int SuscriptorId, string Direccion, string? Sector, int Estrato, CategoriaUso CategoriaUso,
    decimal? Latitud, decimal? Longitud, int? RutaId, int OrdenEnRuta)
    : IComando<ResultadoDto>;

public sealed class EditarPredioValidador : AbstractValidator<EditarPredio>
{
    public EditarPredioValidador()
    {
        RuleFor(c => c.Id).GreaterThan(0);
        RuleFor(c => c.Codigo).NotEmpty().WithMessage("El código del predio es obligatorio.").MaximumLength(30);
        RuleFor(c => c.SuscriptorId).GreaterThan(0).WithMessage("El predio necesita un suscriptor.");
        RuleFor(c => c.Direccion).NotEmpty().WithMessage("La dirección es obligatoria.").MaximumLength(200);
        RuleFor(c => c.Sector).MaximumLength(100);
        RuleFor(c => c.Estrato).InclusiveBetween(0, 6).WithMessage("El estrato va de 0 a 6.");
        RuleFor(c => c.Latitud).InclusiveBetween(-90, 90).When(c => c.Latitud is not null);
        RuleFor(c => c.Longitud).InclusiveBetween(-180, 180).When(c => c.Longitud is not null);
        RuleFor(c => c.OrdenEnRuta).GreaterThanOrEqualTo(0);
    }
}

public sealed class EditarPredioManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<EditarPredio> validador)
    : IManejadorComando<EditarPredio, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EditarPredio comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var predio = await udt.Predios.FirstOrDefaultAsync(p => p.Id == comando.Id, ct);
        if (predio is null) return ResultadoDto.Error("El predio no existe.");

        var codigo = comando.Codigo.Trim().ToUpperInvariant();
        if (await udt.Predios.AnyAsync(p => p.Codigo == codigo && p.Id != comando.Id, ct))
            return ResultadoDto.Error($"Ya existe otro predio con el código {codigo}.");
        if (!await udt.Suscriptores.AnyAsync(s => s.Id == comando.SuscriptorId && s.Activo, ct))
            return ResultadoDto.Error("El suscriptor no existe o está inactivo.");
        if (comando.RutaId is int rutaId && !await udt.Rutas.AnyAsync(r => r.Id == rutaId, ct))
            return ResultadoDto.Error("La ruta no existe.");

        try
        {
            Predio.ValidarEstrato(comando.Estrato, comando.CategoriaUso);
            var cambioDeRuta = predio.RutaId != comando.RutaId;
            predio.Codigo = codigo;
            predio.SuscriptorId = comando.SuscriptorId;
            predio.Direccion = comando.Direccion.Trim();
            predio.Sector = string.IsNullOrWhiteSpace(comando.Sector) ? null : comando.Sector.Trim();
            predio.Estrato = comando.Estrato;
            predio.CategoriaUso = comando.CategoriaUso;
            predio.Latitud = comando.Latitud;
            predio.Longitud = comando.Longitud;
            predio.RutaId = comando.RutaId;
            predio.OrdenEnRuta = comando.RutaId is null
                ? 0
                : (cambioDeRuta && comando.OrdenEnRuta == 0
                    ? await CrearPredioManejador.OrdenEnRutaAsync(udt, comando.RutaId.Value, 0, ct)
                    : comando.OrdenEnRuta);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(predio.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
        catch (DbUpdateException) { return ResultadoDto.Error($"Ya existe otro predio con el código {codigo}."); }
    }
}

// ─── Estado ────────────────────────────────────────────────────────────────────

/// <summary>Activo, suspendido o retirado. Retirar exige que no tenga medidor activo.</summary>
public sealed record CambiarEstadoPredio(int Id, EstadoPredio Estado) : IComando<ResultadoDto>;

public sealed class CambiarEstadoPredioManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<CambiarEstadoPredio, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CambiarEstadoPredio comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);

        var predio = await udt.Predios.FirstOrDefaultAsync(p => p.Id == comando.Id, ct);
        if (predio is null) return ResultadoDto.Error("El predio no existe.");

        if (comando.Estado == EstadoPredio.Retirado &&
            await udt.PrediosMedidores.AnyAsync(pm => pm.PredioId == comando.Id && pm.Hasta == null, ct))
            return ResultadoDto.Error("El predio tiene un medidor instalado; retírelo antes de retirar el predio.");

        predio.Estado = comando.Estado;
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(predio.Id);
    }
}

// ─── Consultas ─────────────────────────────────────────────────────────────────

/// <summary>Búsqueda por código, dirección o nombre del suscriptor, con filtros de sector, ruta y estado.</summary>
public sealed record BuscarPredios(
    string? Texto = null, string? Sector = null, int? RutaId = null, EstadoPredio? Estado = null, int Pagina = 1, int Tamano = 25)
    : IConsulta<PaginaDto<PredioListaDto>>;

public sealed class BuscarPrediosManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<BuscarPredios, PaginaDto<PredioListaDto>>
{
    public async Task<PaginaDto<PredioListaDto>> ManejarAsync(BuscarPredios consulta, CancellationToken ct)
    {
        var pagina = Math.Max(1, consulta.Pagina);
        var tamano = Math.Clamp(consulta.Tamano, 1, 200);

        var query = from p in udt.Predios
                    join s in udt.Suscriptores on p.SuscriptorId equals s.Id
                    select new { p, s };

        if (!string.IsNullOrWhiteSpace(consulta.Texto))
        {
            var texto = consulta.Texto.Trim();
            query = query.Where(x => x.p.Codigo.Contains(texto) || x.p.Direccion.Contains(texto)
                                     || x.s.Nombre.Contains(texto) || x.s.NumeroDocumento.Contains(texto));
        }
        if (!string.IsNullOrWhiteSpace(consulta.Sector)) query = query.Where(x => x.p.Sector == consulta.Sector);
        if (consulta.RutaId is int rutaId) query = query.Where(x => x.p.RutaId == rutaId);
        if (consulta.Estado is EstadoPredio estado) query = query.Where(x => x.p.Estado == estado);

        var total = await query.CountAsync(ct);
        var elementos = await query
            .OrderBy(x => x.p.Codigo)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .Select(x => new PredioListaDto(
                x.p.Id, x.p.Codigo, x.p.Direccion, x.p.Sector, x.p.Estrato, x.p.CategoriaUso.ToString(), x.p.Estado.ToString(),
                x.s.Id, x.s.Nombre,
                x.p.RutaId, udt.Rutas.Where(r => r.Id == x.p.RutaId).Select(r => r.Nombre).FirstOrDefault(), x.p.OrdenEnRuta,
                (from pm in udt.PrediosMedidores
                 join m in udt.Medidores on pm.MedidorId equals m.Id
                 where pm.PredioId == x.p.Id && pm.Hasta == null
                 select m.Serial).FirstOrDefault(),
                udt.AutorizacionesDatos.Any(a => a.PredioId == x.p.Id && a.SupresionSolicitada == null)))
            .ToListAsync(ct);

        return new PaginaDto<PredioListaDto>(elementos, total, pagina, tamano);
    }
}

public sealed record ObtenerPredio(int Id) : IConsulta<PredioDetalleDto?>;

public sealed class ObtenerPredioManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ObtenerPredio, PredioDetalleDto?>
{
    public async Task<PredioDetalleDto?> ManejarAsync(ObtenerPredio consulta, CancellationToken ct)
    {
        var predio = await udt.Predios.FirstOrDefaultAsync(p => p.Id == consulta.Id, ct);
        if (predio is null) return null;

        var suscriptor = await udt.Suscriptores.Where(s => s.Id == predio.SuscriptorId)
            .Select(s => new SuscriptorDto(s.Id, s.TipoDocumento.ToString(), s.NumeroDocumento, s.Nombre, s.Telefono, s.Correo, s.Direccion, s.Activo, 0))
            .FirstAsync(ct);
        var rutaNombre = predio.RutaId is int rid ? await udt.Rutas.Where(r => r.Id == rid).Select(r => r.Nombre).FirstOrDefaultAsync(ct) : null;
        var historial = await HistorialMedidoresDelPredioManejador.HistorialAsync(udt, predio.Id, predio.Codigo, ct);
        var tieneAutorizacion = await udt.AutorizacionesDatos.AnyAsync(a => a.PredioId == predio.Id && a.SupresionSolicitada == null, ct);

        return new PredioDetalleDto(
            predio.Id, predio.Codigo, predio.Direccion, predio.Sector, predio.Estrato, predio.CategoriaUso.ToString(), predio.Estado.ToString(),
            predio.Latitud, predio.Longitud, predio.RutaId, rutaNombre, predio.OrdenEnRuta,
            suscriptor, historial.FirstOrDefault(h => h.Activo), historial, tieneAutorizacion);
    }
}

/// <summary>Los sectores (veredas) que ya están escritos en los predios, para filtrar y autocompletar.</summary>
public sealed record ListarSectores : IConsulta<IReadOnlyList<string>>;

public sealed class ListarSectoresManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ListarSectores, IReadOnlyList<string>>
{
    public async Task<IReadOnlyList<string>> ManejarAsync(ListarSectores consulta, CancellationToken ct) =>
        await udt.Predios.Where(p => p.Sector != null).Select(p => p.Sector!).Distinct().OrderBy(s => s).ToListAsync(ct);
}
