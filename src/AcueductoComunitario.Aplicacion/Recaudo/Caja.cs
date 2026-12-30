using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Recaudo;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Recaudo;

/// <summary>
/// Caja por cajero y jornada. El esperado al cerrar es base + efectivo recibido − efectivo reversado en
/// la sesión; los demás medios se muestran por información pero no entran en el arqueo.
/// </summary>
public static class CajaConsultas
{
    /// <summary>Totales por medio de una sesión: las reversiones ya van con valor negativo, así que la suma neta.</summary>
    public static async Task<List<TotalPorMedioDto>> TotalesPorMedioAsync(IUnidadDeTrabajo udt, int cajaSesionId, CancellationToken ct)
    {
        var filas = await udt.Pagos.Where(p => p.CajaSesionId == cajaSesionId)
            .Join(udt.MediosPago, p => p.MedioPagoId, m => m.Id, (p, m) => new { m.Nombre, m.Tipo, p.Valor, p.Estado })
            .ToListAsync(ct);
        return filas
            .GroupBy(f => new { f.Nombre, f.Tipo })
            .Select(g => new TotalPorMedioDto(g.Key.Nombre, g.Key.Tipo.ToString(),
                g.Count(f => f.Estado != EstadoPago.Reversion), g.Sum(f => f.Valor)))
            .OrderBy(t => t.Tipo).ThenBy(t => t.Medio)
            .ToList();
    }

    public static async Task<CajaSesionDto> ADtoAsync(IUnidadDeTrabajo udt, CajaSesion c, CancellationToken ct) =>
        new(c.Id, c.CajeroUsuarioId, c.AperturaUtc, c.Base, c.CierreUtc, c.Esperado, c.Contado, c.Diferencia,
            c.Estado.ToString(), c.Observacion, await TotalesPorMedioAsync(udt, c.Id, ct));
}

public sealed record AbrirCaja(decimal Base) : IComando<ResultadoDto>;

public sealed class AbrirCajaManejador(IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj)
    : IManejadorComando<AbrirCaja, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(AbrirCaja comando, CancellationToken ct)
    {
        if (actual.AcueductoId is not int acueductoId) return ResultadoDto.Error("No hay un acueducto en contexto.");
        if (usuario.UsuarioId is not string cajero) return ResultadoDto.Error("No hay un usuario en sesión.");

        var abierta = await udt.CajasSesiones.FirstOrDefaultAsync(c => c.CajeroUsuarioId == cajero && c.Estado == EstadoCaja.Abierta, ct);
        if (abierta is not null)
            return ResultadoDto.Error($"Ya tiene una caja abierta desde el {abierta.AperturaUtc:dd/MM/yyyy HH:mm} UTC; ciérrela antes de abrir otra.");

        try
        {
            var caja = CajaSesion.Abrir(acueductoId, cajero, comando.Base, reloj.AhoraUtc);
            udt.Agregar(caja);
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(caja.Id);
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoDto.Error(ex.Message);
        }
    }
}

/// <summary>La caja abierta del usuario en sesión, o null si no tiene.</summary>
public sealed record CajaAbiertaDelUsuario : IConsulta<CajaSesionDto?>;

public sealed class CajaAbiertaDelUsuarioManejador(IUnidadDeTrabajo udt, IUsuarioActual usuario)
    : IManejadorConsulta<CajaAbiertaDelUsuario, CajaSesionDto?>
{
    public async Task<CajaSesionDto?> ManejarAsync(CajaAbiertaDelUsuario consulta, CancellationToken ct)
    {
        if (usuario.UsuarioId is not string cajero) return null;
        var caja = await udt.CajasSesiones.FirstOrDefaultAsync(c => c.CajeroUsuarioId == cajero && c.Estado == EstadoCaja.Abierta, ct);
        return caja is null ? null : await CajaConsultas.ADtoAsync(udt, caja, ct);
    }
}

public sealed record CerrarCaja(decimal Contado, string? Observacion) : IComando<ResultadoDto>;

public sealed class CerrarCajaManejador(IUnidadDeTrabajo udt, IUsuarioActual usuario, IReloj reloj)
    : IManejadorComando<CerrarCaja, ResultadoDto>
{
    public async Task<ResultadoDto> ManejarAsync(CerrarCaja comando, CancellationToken ct)
    {
        if (usuario.UsuarioId is not string cajero) return ResultadoDto.Error("No hay un usuario en sesión.");
        if (comando.Contado < 0) return ResultadoDto.Error("El efectivo contado no puede ser negativo.");

        var caja = await udt.CajasSesiones.FirstOrDefaultAsync(c => c.CajeroUsuarioId == cajero && c.Estado == EstadoCaja.Abierta, ct);
        if (caja is null) return ResultadoDto.Error("No tiene una caja abierta.");

        // Solo el efectivo entra al arqueo. Las reversiones ya van en negativo.
        var efectivo = await udt.Pagos.Where(p => p.CajaSesionId == caja.Id)
            .Join(udt.MediosPago.Where(m => m.Tipo == TipoMedioPago.Efectivo), p => p.MedioPagoId, m => m.Id, (p, m) => p.Valor)
            .SumAsync(ct);

        try
        {
            caja.Cerrar(caja.Base + efectivo, comando.Contado, reloj.AhoraUtc, string.IsNullOrWhiteSpace(comando.Observacion) ? null : comando.Observacion.Trim());
            await udt.GuardarAsync(ct);
            return ResultadoDto.Ok(caja.Id);
        }
        catch (ExcepcionDominio ex)
        {
            return ResultadoDto.Error(ex.Message);
        }
    }
}

/// <summary>Historial de cajas, las más recientes primero; del cajero en sesión o de todos.</summary>
public sealed record ListarCajas(bool SoloMias = false, int Maximo = 100) : IConsulta<IReadOnlyList<CajaSesionDto>>;

public sealed class ListarCajasManejador(IUnidadDeTrabajo udt, IUsuarioActual usuario)
    : IManejadorConsulta<ListarCajas, IReadOnlyList<CajaSesionDto>>
{
    public async Task<IReadOnlyList<CajaSesionDto>> ManejarAsync(ListarCajas consulta, CancellationToken ct)
    {
        var q = udt.CajasSesiones.AsQueryable();
        if (consulta.SoloMias && usuario.UsuarioId is string cajero) q = q.Where(c => c.CajeroUsuarioId == cajero);
        var cajas = await q.OrderByDescending(c => c.AperturaUtc).Take(consulta.Maximo).ToListAsync(ct);

        var resultado = new List<CajaSesionDto>(cajas.Count);
        foreach (var caja in cajas) resultado.Add(await CajaConsultas.ADtoAsync(udt, caja, ct));
        return resultado;
    }
}
