-- Tercera barrera del aislamiento: Row-Level Security de SQL Server.
-- La aplicación fija SESSION_CONTEXT('AcueductoId') y ('EsProveedor') al abrir cada conexión
-- (InterceptorSesionSql). Este script se aplica como migración EF Core y se vuelve a aplicar
-- cada vez que se agrega una tabla con columna AcueductoId.

IF SCHEMA_ID(N'Seguridad') IS NULL EXEC(N'CREATE SCHEMA Seguridad');
GO

-- La política referencia la función con SCHEMABINDING: mientras exista, la función no se puede
-- alterar ("Cannot ALTER ... because it is being referenced by object 'PoliticaAcueducto'").
-- Por eso se suelta ANTES, y se vuelve a crear más abajo cubriendo las tablas de hoy.
IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'PoliticaAcueducto')
    EXEC(N'DROP SECURITY POLICY Seguridad.PoliticaAcueducto;');
GO

CREATE OR ALTER FUNCTION Seguridad.fnAcueductoPredicado(@AcueductoId int)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS Permitido
WHERE @AcueductoId = CAST(SESSION_CONTEXT(N'AcueductoId') AS int)
   OR CAST(SESSION_CONTEXT(N'EsProveedor') AS int) = 1;
GO

-- Política sobre toda tabla de negocio con columna AcueductoId. Se regenera dinámicamente
-- para no olvidar ninguna tabla nueva.
DECLARE @sql nvarchar(max) = N'CREATE SECURITY POLICY Seguridad.PoliticaAcueducto ';
SELECT @sql = @sql + N'
  ADD FILTER PREDICATE Seguridad.fnAcueductoPredicado(AcueductoId) ON ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) + N',
  ADD BLOCK  PREDICATE Seguridad.fnAcueductoPredicado(AcueductoId) ON ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) + N','
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
JOIN sys.columns c ON c.object_id = t.object_id AND c.name = N'AcueductoId'
WHERE t.name NOT IN (N'Licencia', N'UsuarioAcueducto', N'Permiso', N'RefreshToken');  -- tablas globales con AcueductoId como dato, no como tenant

SET @sql = LEFT(@sql, LEN(@sql) - 1) + N' WITH (STATE = ON, SCHEMABINDING = ON);';
EXEC sp_executesql @sql;
GO

-- La bitácora solo admite inserciones desde la aplicación.
CREATE OR ALTER TRIGGER dbo.trAuditoriaInmutable ON dbo.Auditoria
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    RAISERROR(N'La bitácora de auditoría no se puede modificar ni borrar.', 16, 1);
END;
GO
