using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Dominio.Suscriptores;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Suscriptores;

/// <summary>
/// Registra la autorización de datos (Ley 1581) para un predio: el titular es el suscriptor del predio
/// y la versión de la política es la vigente. Sin ella, cada factura del predio sale con aviso.
/// </summary>
public sealed record RegistrarAutorizacionDePredio(int PredioId, TipoAutorizacion Tipo, DateOnly Fecha, string? RutaEvidencia)
    : IComando<ResultadoDto>;

public sealed class RegistrarAutorizacionDePredioValidador : AbstractValidator<RegistrarAutorizacionDePredio>
{
    public RegistrarAutorizacionDePredioValidador()
    {
        RuleFor(c => c.PredioId).GreaterThan(0);
        RuleFor(c => c.RutaEvidencia).NotEmpty().When(c => c.Tipo == TipoAutorizacion.Verbal)
            .WithMessage("Una autorización verbal necesita evidencia (audio o acta).");
        RuleFor(c => c.RutaEvidencia).MaximumLength(500);
    }
}

public sealed class RegistrarAutorizacionDePredioManejador(
    IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<RegistrarAutorizacionDePredio> validador)
    : IManejadorComando<RegistrarAutorizacionDePredio, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(RegistrarAutorizacionDePredio comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error(Textos.SinAcueducto);

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid) return ResultadoDto.Error(Textos.Errores(validacion));

        var titular = await (from p in udt.Predios
                             join s in udt.Suscriptores on p.SuscriptorId equals s.Id
                             where p.Id == comando.PredioId
                             select new { s.NumeroDocumento, s.Nombre }).FirstOrDefaultAsync(ct);
        if (titular is null) return ResultadoDto.Error("El predio no existe.");

        if (await udt.AutorizacionesDatos.AnyAsync(a => a.PredioId == comando.PredioId && a.SupresionSolicitada == null, ct))
            return ResultadoDto.Error("El predio ya tiene una autorización vigente.");

        var politica = await udt.PoliticasTratamiento.OrderByDescending(p => p.VigenteDesde).FirstOrDefaultAsync(ct);
        if (politica is null) return ResultadoDto.Error("El acueducto no tiene publicada una política de tratamiento de datos.");

        try
        {
            var autorizacion = AutorizacionDatos.Registrar(acueductoId, titular.NumeroDocumento, titular.Nombre, comando.Tipo,
                comando.Fecha, politica.VersionPolitica, comando.RutaEvidencia);
            autorizacion.PredioId = comando.PredioId;
            udt.Agregar(autorizacion);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(autorizacion.Id);
        }
        catch (ExcepcionDominio ex) { return ResultadoDto.Error(ex.Message); }
    }
}

/// <summary>Predios activos o suspendidos sin autorización de datos vigente: los que saldrán con aviso en la factura.</summary>
public sealed record PrediosSinAutorizacion : IConsulta<IReadOnlyList<PredioSinAutorizacionDto>>;

public sealed class PrediosSinAutorizacionManejador(IUnidadDeTrabajo udt)
    : IManejadorConsulta<PrediosSinAutorizacion, IReadOnlyList<PredioSinAutorizacionDto>>
{
    public async Task<IReadOnlyList<PredioSinAutorizacionDto>> ManejarAsync(PrediosSinAutorizacion consulta, CancellationToken ct) =>
        await (from p in udt.Predios
               join s in udt.Suscriptores on p.SuscriptorId equals s.Id
               where p.Estado != EstadoPredio.Retirado
                     && !udt.AutorizacionesDatos.Any(a => a.PredioId == p.Id && a.SupresionSolicitada == null)
               orderby p.Codigo
               select new PredioSinAutorizacionDto(p.Id, p.Codigo, p.Direccion, s.Nombre, s.NumeroDocumento))
            .ToListAsync(ct);
}
