<#
.SYNOPSIS
  Instalador mínimo de Acueducto Comunitario en modo Local (fase 0).

.DESCRIPTION
  Publica los sitios Web y Api, crea la base de datos con las migraciones, aplica la política
  de Row-Level Security, registra el acueducto de esta instalación y deja los sitios en IIS y
  el servicio de Trabajos como servicio de Windows.

  Requisitos previos (el instalador completo de la fase 6 los instala solo):
    - .NET 9 Hosting Bundle   https://dotnet.microsoft.com/download/dotnet/9.0
    - SQL Server Express       con autenticación de Windows habilitada
    - IIS con el módulo ASP.NET Core

.EXAMPLE
  .\Instalar-Local.ps1 -NombreAcueducto "Acueducto Comunitario JAC Tobía Chica" -Codigo tobia-chica
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $NombreAcueducto,
    [Parameter(Mandatory)] [string] $Codigo,
    [string] $Servidor = "localhost\SQLEXPRESS",
    [string] $BaseDatos = "AcueductoComunitario",
    [string] $Destino = "C:\AcueductoComunitario",
    [int] $PuertoWeb = 8080,
    [int] $PuertoApi = 8081
)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$cadena = "Server=$Servidor;Database=$BaseDatos;Trusted_Connection=True;TrustServerCertificate=True"

Write-Host "1. Publicando Web, Api y Trabajos en $Destino"
foreach ($p in "Web", "Api", "Trabajos") {
    dotnet publish "$raiz\src\AcueductoComunitario.$p" -c Release -o "$Destino\$p" --nologo | Out-Null
}

Write-Host "2. Creando la base de datos y aplicando las migraciones (esquema y Row-Level Security)"
sqlcmd -S $Servidor -E -Q "IF DB_ID('$BaseDatos') IS NULL CREATE DATABASE [$BaseDatos];" -b
$env:ConnectionStrings__Acueducto = $cadena
$env:AcueductoComunitario__Modo = "Local"
$env:AcueductoComunitario__AcueductoLocalId = "1"
dotnet "$Destino\Api\AcueductoComunitario.Api.dll" --solo-migrar

Write-Host "3. Esquema listo"

Write-Host "4. Registrando el acueducto '$NombreAcueducto' ($Codigo)"
$sql = @"
IF NOT EXISTS (SELECT 1 FROM Acueducto WHERE Codigo = '$Codigo')
  INSERT INTO Acueducto (Nombre, Codigo, Periodicidad, ZonaHoraria, Activo, CreadoUtc)
  VALUES (N'$NombreAcueducto', '$Codigo', 2, 'America/Bogota', 1, SYSUTCDATETIME());
SELECT Id FROM Acueducto WHERE Codigo = '$Codigo';
"@
$id = (sqlcmd -S $Servidor -d $BaseDatos -E -Q $sql -h -1 -W | Select-Object -Last 1).Trim()

Write-Host "5. Escribiendo appsettings.Production.json (Modo Local, AcueductoLocalId = $id)"
foreach ($p in "Web", "Api", "Trabajos") {
    @{
        ConnectionStrings = @{ Acueducto = $cadena }
        AcueductoComunitario = @{ Modo = "Local"; AcueductoLocalId = [int]$id; RutaArchivos = "$Destino\archivos" }
    } | ConvertTo-Json -Depth 4 | Set-Content "$Destino\$p\appsettings.Production.json" -Encoding UTF8
}
New-Item -ItemType Directory -Force "$Destino\archivos" | Out-Null

Write-Host "6. Configurando IIS"
Import-Module WebAdministration
foreach ($p in @{ Web = $PuertoWeb; Api = $PuertoApi }.GetEnumerator()) {
    $nombre = "AcueductoComunitario.$($p.Key)"
    if (-not (Test-Path "IIS:\AppPools\$nombre")) {
        New-WebAppPool -Name $nombre | Out-Null
        Set-ItemProperty "IIS:\AppPools\$nombre" managedRuntimeVersion ""
    }
    if (-not (Test-Path "IIS:\Sites\$nombre")) {
        New-Website -Name $nombre -Port $p.Value -PhysicalPath "$Destino\$($p.Key)" -ApplicationPool $nombre | Out-Null
    }
}

Write-Host "7. Registrando el servicio de Windows de Trabajos"
$servicio = "AcueductoComunitario.Trabajos"
if (-not (Get-Service $servicio -ErrorAction SilentlyContinue)) {
    New-Service -Name $servicio -BinaryPathName "$Destino\Trabajos\AcueductoComunitario.Trabajos.exe" -StartupType Automatic -DisplayName "Acueducto Comunitario - Trabajos" | Out-Null
}
Start-Service $servicio

Write-Host ""
Write-Host "Listo. Oficina: http://localhost:$PuertoWeb  ·  API: http://localhost:$PuertoApi/api/v1/salud"
Write-Host "Siguiente paso: crear el primer administrador (fase 0, pendiente en el instalador completo)."
