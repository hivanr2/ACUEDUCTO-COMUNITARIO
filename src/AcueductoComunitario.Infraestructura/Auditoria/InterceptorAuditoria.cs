using System.Text.Json;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Auditoria;
using AcueductoComunitario.Dominio.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AcueductoComunitario.Infraestructura.Auditoria;

/// <summary>
/// Bitácora inmutable: por cada inserción, modificación o eliminación de una entidad de
/// negocio escribe un RegistroAuditoria con los valores antes y después y el hash encadenado
/// con el registro anterior del acueducto.
/// </summary>
public sealed class InterceptorAuditoria(IAcueductoActual acueducto, IUsuarioActual usuario, IReloj reloj) : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly List<(EntityEntry Entrada, AccionAuditoria Accion, string? Antes)> _pendientes = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData datos, InterceptionResult<int> resultado)
    {
        Capturar(datos.Context);
        return base.SavingChanges(datos, resultado);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData datos, InterceptionResult<int> resultado, CancellationToken ct = default)
    {
        Capturar(datos.Context);
        return base.SavingChangesAsync(datos, resultado, ct);
    }

    public override int SavedChanges(SaveChangesCompletedEventData datos, int resultado)
    {
        EscribirRegistrosAsync(datos.Context, CancellationToken.None).GetAwaiter().GetResult();
        return base.SavedChanges(datos, resultado);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData datos, int resultado, CancellationToken ct = default)
    {
        await EscribirRegistrosAsync(datos.Context, ct);
        return await base.SavedChangesAsync(datos, resultado, ct);
    }

    private void Capturar(DbContext? contexto)
    {
        if (contexto is null) return;
        _pendientes.Clear();

        foreach (var entrada in contexto.ChangeTracker.Entries())
        {
            if (entrada.Entity is RegistroAuditoria)
            {
                if (entrada.State is EntityState.Modified or EntityState.Deleted)
                    throw new ExcepcionDominio("La bitácora de auditoría no se puede modificar ni borrar.");
                continue;
            }

            if (entrada.Entity is not IDeAcueducto) continue;

            var accion = entrada.State switch
            {
                EntityState.Added => AccionAuditoria.Insercion,
                EntityState.Modified => AccionAuditoria.Modificacion,
                EntityState.Deleted => AccionAuditoria.Eliminacion,
                _ => (AccionAuditoria?)null
            };
            if (accion is null) continue;

            var antes = accion == AccionAuditoria.Insercion ? null : Serializar(entrada, original: true);
            _pendientes.Add((entrada, accion.Value, antes));
        }
    }

    private async Task EscribirRegistrosAsync(DbContext? contexto, CancellationToken ct)
    {
        if (contexto is null || _pendientes.Count == 0 || acueducto.AcueductoId is not int acueductoId) return;

        var pendientes = _pendientes.ToList();
        _pendientes.Clear();

        var set = contexto.Set<RegistroAuditoria>();
        var hashAnterior = await set.IgnoreQueryFilters()
            .Where(r => r.AcueductoId == acueductoId)
            .OrderByDescending(r => r.Id)
            .Select(r => r.Hash)
            .FirstOrDefaultAsync(ct) ?? RegistroAuditoria.HashGenesis;

        var ahora = reloj.AhoraUtc;
        foreach (var (entrada, accion, antes) in pendientes)
        {
            var despues = accion == AccionAuditoria.Eliminacion ? null : Serializar(entrada, original: false);
            var clave = string.Join(",", entrada.Metadata.FindPrimaryKey()!.Properties.Select(p => entrada.Property(p.Name).CurrentValue));
            var registro = RegistroAuditoria.Crear(
                acueductoId, usuario.UsuarioId, entrada.Metadata.ClrType.Name, clave, accion, antes, despues, hashAnterior, ahora);
            set.Add(registro);
            hashAnterior = registro.Hash;
        }

        // Un segundo SaveChanges solo con los registros de auditoría; Capturar los ignora.
        await contexto.SaveChangesAsync(ct);
    }

    private static string Serializar(EntityEntry entrada, bool original)
    {
        var valores = new Dictionary<string, object?>();
        foreach (var propiedad in entrada.Properties)
        {
            if (propiedad.Metadata.Name == nameof(Entidad.Version)) continue;
            valores[propiedad.Metadata.Name] = original ? propiedad.OriginalValue : propiedad.CurrentValue;
        }
        return JsonSerializer.Serialize(valores, Json);
    }
}
