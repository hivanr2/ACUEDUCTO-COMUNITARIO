using System.Data.Common;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Dominio.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AcueductoComunitario.Infraestructura.Aislamiento;

/// <summary>
/// Segunda barrera, lado escritura: asigna AcueductoId en inserciones y rechaza cualquier
/// cambio sobre una entidad de otro acueducto.
/// </summary>
public sealed class InterceptorAislamientoEscritura(IAcueductoActual actual) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData datos, InterceptionResult<int> resultado)
    {
        Aplicar(datos.Context);
        return base.SavingChanges(datos, resultado);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData datos, InterceptionResult<int> resultado, CancellationToken ct = default)
    {
        Aplicar(datos.Context);
        return base.SavingChangesAsync(datos, resultado, ct);
    }

    private void Aplicar(DbContext? contexto)
    {
        if (contexto is null) return;

        foreach (var entrada in contexto.ChangeTracker.Entries<IDeAcueducto>())
        {
            switch (entrada.State)
            {
                case EntityState.Added:
                    if (actual.AcueductoId is not int id)
                        throw new ExcepcionAislamiento($"No hay acueducto en contexto para insertar {entrada.Metadata.ClrType.Name}.");
                    if (entrada.Entity.AcueductoId != 0 && entrada.Entity.AcueductoId != id)
                        throw new ExcepcionAislamiento($"Intento de insertar {entrada.Metadata.ClrType.Name} en el acueducto {entrada.Entity.AcueductoId} desde el acueducto {id}.");
                    entrada.Entity.AcueductoId = id;
                    break;

                case EntityState.Modified:
                case EntityState.Deleted:
                    if (entrada.Entity.AcueductoId != actual.AcueductoId)
                        throw new ExcepcionAislamiento($"Intento de cambiar {entrada.Metadata.ClrType.Name} del acueducto {entrada.Entity.AcueductoId} desde el acueducto {actual.AcueductoId}.");
                    if (entrada.State == EntityState.Modified && entrada.Property(nameof(IDeAcueducto.AcueductoId)).IsModified)
                        throw new ExcepcionAislamiento("AcueductoId no se puede cambiar.");
                    break;
            }
        }
    }
}

/// <summary>
/// Tercera barrera: fija SESSION_CONTEXT('AcueductoId') al abrir cada conexión para que la
/// política de Row-Level Security de SQL Server filtre y bloquee filas ajenas, incluso ante
/// SQL crudo o un filtro olvidado. Solo actúa sobre SQL Server.
/// </summary>
public sealed class InterceptorSesionSql(IAcueductoActual actual) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection conexion, ConnectionEndEventData datos)
    {
        FijarContexto(conexion);
        base.ConnectionOpened(conexion, datos);
    }

    public override async Task ConnectionOpenedAsync(DbConnection conexion, ConnectionEndEventData datos, CancellationToken ct = default)
    {
        await FijarContextoAsync(conexion, ct);
        await base.ConnectionOpenedAsync(conexion, datos, ct);
    }

    private static bool EsSqlServer(DbConnection conexion) =>
        conexion.GetType().FullName?.Contains("SqlClient", StringComparison.Ordinal) == true;

    private void FijarContexto(DbConnection conexion)
    {
        if (!EsSqlServer(conexion)) return;
        using var cmd = Preparar(conexion);
        cmd.ExecuteNonQuery();
    }

    private async Task FijarContextoAsync(DbConnection conexion, CancellationToken ct)
    {
        if (!EsSqlServer(conexion)) return;
        await using var cmd = Preparar(conexion);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private DbCommand Preparar(DbConnection conexion)
    {
        var cmd = conexion.CreateCommand();
        cmd.CommandText = "EXEC sp_set_session_context @key = N'AcueductoId', @value = @id, @read_only = 0; " +
                          "EXEC sp_set_session_context @key = N'EsProveedor', @value = @prov, @read_only = 0;";
        var pId = cmd.CreateParameter(); pId.ParameterName = "@id"; pId.Value = (object?)actual.AcueductoId ?? DBNull.Value;
        var pProv = cmd.CreateParameter(); pProv.ParameterName = "@prov"; pProv.Value = actual.EsProveedor ? 1 : 0;
        cmd.Parameters.Add(pId);
        cmd.Parameters.Add(pProv);
        return cmd;
    }
}
