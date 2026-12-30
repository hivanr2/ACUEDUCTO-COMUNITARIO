using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Suscriptores;

internal static class Textos
{
    public const string SinAcueducto = "No hay un acueducto en contexto.";

    public static string Errores(FluentValidation.Results.ValidationResult v) =>
        string.Join(" ", v.Errors.Select(e => e.ErrorMessage));
}

// ─── Crear ─────────────────────────────────────────────────────────────────────

public sealed record CrearSuscriptor(
    TipoDocumento TipoDocumento, string NumeroDocumento, string Nombre, string? Telefono, string? Correo, string? Direccion)
    : IComando<ResultadoDto>;

public sealed class CrearSuscriptorValidador : AbstractValidator<CrearSuscriptor>
{
    public CrearSuscriptorValidador()
    {
        RuleFor(c => c.NumeroDocumento).NotEmpty().WithMessage("El número de documento es obligatorio.").MaximumLength(30);
        RuleFor(c => c.Nombre).NotEmpty().WithMessage("El nombre es obligatorio.").MaximumLength(150);
        RuleFor(c => c.Telefono).MaximumLength(30);
        RuleFor(c => c.Correo).MaximumLength(150).EmailAddress().When(c => !string.IsNullOrWhiteSpace(c.Correo))
            .WithMessage("El correo no tiene un formato válido.");
        RuleFor(c => c.Direccion).MaximumLength(200);
    }
}

public sealed class CrearSuscriptorManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<CrearSuscriptor> validador)
    : IManejadorComando<CrearSuscriptor, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CrearSuscriptor comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var documento = comando.NumeroDocumento.Trim();
        if (await udt.Suscriptores.AnyAsync(s => s.NumeroDocumento == documento, ct))
            return ResultadoDto.Error($"Ya existe un suscriptor con el documento {documento}.");

        try
        {
            var suscriptor = Suscriptor.Crear(acueductoId, comando.TipoDocumento, documento, comando.Nombre,
                comando.Telefono, comando.Correo, comando.Direccion);
            udt.Agregar(suscriptor);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(suscriptor.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
        catch (DbUpdateException) { return ResultadoDto.Error($"Ya existe un suscriptor con el documento {documento}."); }
    }
}

// ─── Editar ────────────────────────────────────────────────────────────────────

public sealed record EditarSuscriptor(
    int Id, TipoDocumento TipoDocumento, string NumeroDocumento, string Nombre, string? Telefono, string? Correo, string? Direccion)
    : IComando<ResultadoDto>;

public sealed class EditarSuscriptorValidador : AbstractValidator<EditarSuscriptor>
{
    public EditarSuscriptorValidador()
    {
        RuleFor(c => c.Id).GreaterThan(0);
        RuleFor(c => c.NumeroDocumento).NotEmpty().WithMessage("El número de documento es obligatorio.").MaximumLength(30);
        RuleFor(c => c.Nombre).NotEmpty().WithMessage("El nombre es obligatorio.").MaximumLength(150);
        RuleFor(c => c.Telefono).MaximumLength(30);
        RuleFor(c => c.Correo).MaximumLength(150).EmailAddress().When(c => !string.IsNullOrWhiteSpace(c.Correo))
            .WithMessage("El correo no tiene un formato válido.");
        RuleFor(c => c.Direccion).MaximumLength(200);
    }
}

public sealed class EditarSuscriptorManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<EditarSuscriptor> validador)
    : IManejadorComando<EditarSuscriptor, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(EditarSuscriptor comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var suscriptor = await udt.Suscriptores.FirstOrDefaultAsync(s => s.Id == comando.Id, ct);
        if (suscriptor is null) return ResultadoDto.Error("El suscriptor no existe.");
        if (suscriptor.AnonimizadoUtc is not null) return ResultadoDto.Error("Un suscriptor suprimido no se edita.");

        var documento = comando.NumeroDocumento.Trim();
        if (await udt.Suscriptores.AnyAsync(s => s.NumeroDocumento == documento && s.Id != comando.Id, ct))
            return ResultadoDto.Error($"Ya existe otro suscriptor con el documento {documento}.");

        suscriptor.TipoDocumento = comando.TipoDocumento;
        suscriptor.NumeroDocumento = documento;
        suscriptor.Nombre = comando.Nombre.Trim();
        suscriptor.Telefono = Limpiar(comando.Telefono);
        suscriptor.Correo = Limpiar(comando.Correo)?.ToLowerInvariant();
        suscriptor.Direccion = Limpiar(comando.Direccion);

        try
        {
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(suscriptor.Id);
        }
        catch (DbUpdateException) { return ResultadoDto.Error($"Ya existe otro suscriptor con el documento {documento}."); }
    }

    private static string? Limpiar(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}

// ─── Activar / inactivar ───────────────────────────────────────────────────────

/// <summary>Nada se borra: un suscriptor con historia se inactiva. Con predios activos no se inactiva.</summary>
public sealed record CambiarEstadoSuscriptor(int Id, bool Activo) : IComando<ResultadoDto>;

public sealed class CambiarEstadoSuscriptorManejador(IUnidadDeTrabajo udt, IAcueductoActual actual)
    : IManejadorComando<CambiarEstadoSuscriptor, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CambiarEstadoSuscriptor comando, CancellationToken ct)
    {
        if (actual.AcueductoId is null) return ResultadoDto.Error(Textos.SinAcueducto);

        var suscriptor = await udt.Suscriptores.FirstOrDefaultAsync(s => s.Id == comando.Id, ct);
        if (suscriptor is null) return ResultadoDto.Error("El suscriptor no existe.");

        if (!comando.Activo)
        {
            var prediosActivos = await udt.Predios.CountAsync(p => p.SuscriptorId == comando.Id && p.Estado != EstadoPredio.Retirado, ct);
            if (prediosActivos > 0)
                return ResultadoDto.Error($"El suscriptor tiene {prediosActivos} predio(s) sin retirar; retírelos o asígnelos a otro suscriptor antes de inactivarlo.");
        }
        else if (suscriptor.AnonimizadoUtc is not null)
        {
            return ResultadoDto.Error("Un suscriptor suprimido no se reactiva.");
        }

        suscriptor.Activo = comando.Activo;
        await udt.GuardarAsync(ct);
        return ResultadoDto.Ok(suscriptor.Id);
    }
}

// ─── Consultas ─────────────────────────────────────────────────────────────────

/// <summary>Búsqueda por nombre o documento, paginada. Texto vacío lista todos.</summary>
public sealed record BuscarSuscriptores(string? Texto, bool SoloActivos = true, int Pagina = 1, int Tamano = 25)
    : IConsulta<PaginaDto<SuscriptorDto>>;

public sealed class BuscarSuscriptoresManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<BuscarSuscriptores, PaginaDto<SuscriptorDto>>
{
    public async Task<PaginaDto<SuscriptorDto>> ManejarAsync(BuscarSuscriptores consulta, CancellationToken ct)
    {
        var pagina = Math.Max(1, consulta.Pagina);
        var tamano = Math.Clamp(consulta.Tamano, 1, 200);

        var query = udt.Suscriptores.AsQueryable();
        if (consulta.SoloActivos) query = query.Where(s => s.Activo);
        if (!string.IsNullOrWhiteSpace(consulta.Texto))
        {
            var texto = consulta.Texto.Trim();
            query = query.Where(s => s.Nombre.Contains(texto) || s.NumeroDocumento.Contains(texto));
        }

        var total = await query.CountAsync(ct);
        var elementos = await query
            .OrderBy(s => s.Nombre)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .Select(s => new SuscriptorDto(
                s.Id, s.TipoDocumento.ToString(), s.NumeroDocumento, s.Nombre, s.Telefono, s.Correo, s.Direccion, s.Activo,
                udt.Predios.Count(p => p.SuscriptorId == s.Id && p.Estado != EstadoPredio.Retirado)))
            .ToListAsync(ct);

        return new PaginaDto<SuscriptorDto>(elementos, total, pagina, tamano);
    }
}

public sealed record ObtenerSuscriptor(int Id) : IConsulta<SuscriptorDto?>;

public sealed class ObtenerSuscriptorManejador(IUnidadDeTrabajo udt) : IManejadorConsulta<ObtenerSuscriptor, SuscriptorDto?>
{
    public Task<SuscriptorDto?> ManejarAsync(ObtenerSuscriptor consulta, CancellationToken ct) =>
        udt.Suscriptores.Where(s => s.Id == consulta.Id)
            .Select(s => new SuscriptorDto(
                s.Id, s.TipoDocumento.ToString(), s.NumeroDocumento, s.Nombre, s.Telefono, s.Correo, s.Direccion, s.Activo,
                udt.Predios.Count(p => p.SuscriptorId == s.Id && p.Estado != EstadoPredio.Retirado)))
            .FirstOrDefaultAsync(ct);
}
