<#
.SYNOPSIS
    Genera el instalador de Windows de Inventario del Hogar con Velopack (T-12.04).

.DESCRIPTION
    1. Restaura vpk (herramienta local de dotnet, ver .config/dotnet-tools.json).
    2. Publica src/HomeInventory.Desktop para win-x64, autocontenido: no hace
       falta instalar .NET en la PC de destino.
    3. Empaqueta con «vpk pack» en artifacts/release/<versión>.

    Resultado principal: HomeInventory-win-Setup.exe. Instala en
    %LOCALAPPDATA%\HomeInventory y crea accesos en el escritorio y el menú
    Inicio. Los datos siguen en %LOCALAPPDATA%\InventarioDelHogar: instalar
    una versión nueva encima o desinstalar no los toca.

    La app no busca actualizaciones (decisión del usuario, 2026-12-10): cada
    versión nueva se instala ejecutando su Setup.exe.

.PARAMETER Version
    Versión semántica, por ejemplo 1.0.0. Debe ser mayor que la instalada.

.EXAMPLE
    ./tools/publish-release.ps1 -Version 1.0.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string] $Version
)

$ErrorActionPreference = 'Stop'

$repository_root = Split-Path -Parent $PSScriptRoot
$project_path = Join-Path $repository_root 'src/HomeInventory.Desktop/HomeInventory.Desktop.csproj'
$icon_path = Join-Path $repository_root 'src/HomeInventory.Desktop/Assets/AppIcon.ico'
$publish_directory = Join-Path $repository_root "artifacts/publish/$Version"
$release_directory = Join-Path $repository_root "artifacts/release/$Version"

function Invoke-Checked([string] $description, [scriptblock] $command) {
    Write-Host "==> $description"
    & $command
    if ($LASTEXITCODE -ne 0) {
        throw "Falló: $description (código $LASTEXITCODE)."
    }
}

Push-Location $repository_root
try {
    Invoke-Checked 'Restaurar herramientas locales (vpk)' { dotnet tool restore }

    if (Test-Path $publish_directory) {
        Remove-Item -Recurse -Force $publish_directory
    }

    Invoke-Checked "Publicar win-x64 autocontenido $Version" {
        dotnet publish $project_path `
            --configuration Release `
            --runtime win-x64 `
            --self-contained true `
            --output $publish_directory `
            -p:Version=$Version
    }

    Invoke-Checked "Empaquetar con Velopack $Version" {
        dotnet vpk pack `
            --packId HomeInventory `
            --packVersion $Version `
            --packTitle 'Inventario del Hogar' `
            --packDir $publish_directory `
            --mainExe HomeInventory.Desktop.exe `
            --icon $icon_path `
            --outputDir $release_directory
    }

    Write-Host ""
    Write-Host "Listo. Instalador: $(Join-Path $release_directory 'HomeInventory-win-Setup.exe')"
}
finally {
    Pop-Location
}
