using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Auditoria;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Trabajos;

/// <summary>
/// Patrón de todo trabajo programado: por cada acueducto activo se abre un scope, se fija el
/// acueducto actual y se ejecuta la tarea. Este primero verifica a diario que la cadena de
/// auditoría de cada acueducto esté intacta. Las cartas de cobro, respaldos, alertas de
/// vencimiento, SUI y conciliación de Wompi siguen el mismo patrón en fases posteriores.
/// </summary>
public sealed class TrabajoVerificarAuditoria(IServiceScopeFactory scopes, ILogger<TrabajoVerificarAuditoria> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await VerificarTodosAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Falló la verificación de auditoría");
            }

            await Task.Delay(TimeSpan.FromHours(24), ct);
        }
    }

    private async Task VerificarTodosAsync(CancellationToken ct)
    {
        List<int> acueductos;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AcueductoDbContext>();
            acueductos = await db.AcueductosSet.Where(a => a.Activo).Select(a => a.Id).ToListAsync(ct);
        }

        foreach (var acueductoId in acueductos)
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<IAcueductoActual>().Fijar(acueductoId);
            var db = scope.ServiceProvider.GetRequiredService<AcueductoDbContext>();

            var registros = await db.AuditoriaSet.OrderBy(r => r.Id).ToListAsync(ct);
            if (RegistroAuditoria.CadenaIntacta(registros))
                log.LogInformation("Acueducto {Acueducto}: cadena de auditoría intacta ({Registros} registros)", acueductoId, registros.Count);
            else
                log.LogCritical("Acueducto {Acueducto}: la cadena de auditoría está ROTA", acueductoId);
        }
    }
}
