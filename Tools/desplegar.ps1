[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('development', 'production')] [string]$Entorno,
    [Parameter(Mandatory)] [guid]$Proyecto,
    [switch]$Simular,
    [switch]$Confirmar
)
$ErrorActionPreference = 'Stop'
function Ejecutar([string]$Programa, [string[]]$Argumentos) {
    & $Programa @Argumentos
    if ($LASTEXITCODE -ne 0) { throw "$Programa terminó con código $LASTEXITCODE." }
}
if ($Entorno -eq 'production' -and !$Simular -and !$Confirmar) {
    throw 'Agrega -Confirmar para desplegar en production.'
}
$raiz = Split-Path $PSScriptRoot -Parent
Push-Location $raiz
try {
    Write-Output "Destino: $Entorno"
    Ejecutar dotnet @('test', 'Tienda/Tienda.sln', '--nologo', '-p:NuGetAudit=false')
    $destino = @('-p', $Proyecto.ToString(), '-e', $Entorno)
    $archivos = @('Tienda/trofeos_dvsc.lb', 'Tienda/S11-politica-ranking.ac',
        'Tienda/S11-temporada.rc', 'Tienda/S12-campana-evento.rc')
    foreach ($archivo in $archivos) { Get-Content $archivo -Raw | ConvertFrom-Json | Out-Null }
    if ($Simular) {
        Write-Output 'Simulación local: pruebas y JSON correctos; se omiten las llamadas a UGS.'
        $archivos
        Write-Output 'Después de la configuración se publicaría el módulo Tienda.'
        return
    }
    $respaldo = Join-Path $raiz ('Temp/Tienda-respaldo-' + $Entorno + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    New-Item -ItemType Directory -Path $respaldo | Out-Null
    Ejecutar ugs (@('cloud-code', 'modules', 'export', $respaldo, 'modulos.zip') + $destino)
    Ejecutar ugs (@('deploy') + $archivos + $destino)
    Ejecutar ugs (@('deploy', 'Tienda/Tienda.sln') + $destino)
    Ejecutar ugs (@('cloud-code', 'modules', 'get', 'Tienda') + $destino)
}
finally { Pop-Location }
