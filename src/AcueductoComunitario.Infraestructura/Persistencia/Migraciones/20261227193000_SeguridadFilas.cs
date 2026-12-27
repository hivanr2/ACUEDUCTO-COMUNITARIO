using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AcueductoComunitario.Infraestructura.Persistencia.Migraciones;

/// <summary>
/// Tercera barrera del aislamiento como migración: la política de Row-Level Security y el
/// trigger que hace inmutable la bitácora (Persistencia/Sql/rls.sql). Escrita a mano; se
/// vuelve a aplicar con una migración nueva cada vez que entra una tabla con AcueductoId.
/// </summary>
[DbContext(typeof(AcueductoDbContext))]
[Migration("20261227193000_SeguridadFilas")]
public sealed class SeguridadFilas : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var lote in Migrador.LotesSeguridadFilas())
            migrationBuilder.Sql(lote);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'PoliticaAcueducto') DROP SECURITY POLICY Seguridad.PoliticaAcueducto;");
        migrationBuilder.Sql("IF OBJECT_ID(N'Seguridad.fnAcueductoPredicado') IS NOT NULL DROP FUNCTION Seguridad.fnAcueductoPredicado;");
        migrationBuilder.Sql("IF OBJECT_ID(N'dbo.trAuditoriaInmutable') IS NOT NULL DROP TRIGGER dbo.trAuditoriaInmutable;");
    }
}
