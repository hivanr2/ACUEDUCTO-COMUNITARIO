using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.ProteccionDatos;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.ProteccionDatos;

/// <summary>Registra la autorización de datos personales (Ley 1581) de un titular en el acueducto actual.</summary>
public sealed record RegistrarAutorizacionDatos(
    string DocumentoTitular, string NombreTitular, TipoAutorizacion Tipo, DateOnly Fecha, string? RutaEvidencia)
    : IComando<ResultadoDto>;

public sealed class RegistrarAutorizacionDatosValidador : AbstractValidator<RegistrarAutorizacionDatos>
{
    public RegistrarAutorizacionDatosValidador()
    {
        RuleFor(c => c.DocumentoTitular).NotEmpty().MaximumLength(30);
        RuleFor(c => c.NombreTitular).NotEmpty().MaximumLength(150);
        RuleFor(c => c.RutaEvidencia).NotEmpty().When(c => c.Tipo == TipoAutorizacion.Verbal)
            .WithMessage("Una autorización verbal necesita evidencia.");
    }
}

public sealed class RegistrarAutorizacionDatosManejador(
    IUnidadDeTrabajo udt, IAcueductoActual actual, IValidator<RegistrarAutorizacionDatos> validador)
    : IManejadorComando<RegistrarAutorizacionDatos, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(RegistrarAutorizacionDatos comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId)
            return ResultadoDto.Error("No hay un acueducto en contexto.");

        var validacion = await validador.ValidateAsync(comando, ct);
        if (!validacion.IsValid)
            return ResultadoDto.Error(string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage)));

        var politica = await udt.PoliticasTratamiento
            .OrderByDescending(p => p.VigenteDesde)
            .FirstOrDefaultAsync(ct);
        if (politica is null)
            return ResultadoDto.Error("El acueducto no tiene publicada una política de tratamiento de datos.");

        try
        {
            var autorizacion = AutorizacionDatos.Registrar(
                acueductoId, comando.DocumentoTitular, comando.NombreTitular, comando.Tipo, comando.Fecha,
                politica.VersionPolitica, comando.RutaEvidencia);
            udt.Agregar(autorizacion);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(autorizacion.Id);
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoDto.Error(ex.Message);
        }
    }
}

/// <summary>¿El titular tiene autorización vigente en el acueducto actual?</summary>
public sealed record TieneAutorizacionVigente(string DocumentoTitular) : IConsulta<bool>;

public sealed class TieneAutorizacionVigenteManejador(IUnidadDeTrabajo udt)
    : IManejadorConsulta<TieneAutorizacionVigente, bool>
{
    public Task<bool> ManejarAsync(TieneAutorizacionVigente consulta, CancellationToken ct) =>
        udt.AutorizacionesDatos.AnyAsync(a => a.DocumentoTitular == consulta.DocumentoTitular && a.SupresionSolicitada == null, ct);
}
