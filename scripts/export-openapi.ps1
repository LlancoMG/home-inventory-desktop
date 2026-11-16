[CmdletBinding()]
param(
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\contract\openapi.json'),
    [string]$Configuration = 'Release',
    [int]$Port = 5099,
    [int]$TimeoutSeconds = 60
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repository_root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$output_path = [System.IO.Path]::GetFullPath($OutputPath)
$base_url = "http://127.0.0.1:$Port"
$health_url = "$base_url/api/v1/health"
$document_url = "$base_url/openapi/v1.json"
$project = Join-Path $repository_root 'tests\HomeInventory.Api.TestHost\HomeInventory.Api.TestHost.csproj'
$assembly = Join-Path $repository_root "tests\HomeInventory.Api.TestHost\bin\$Configuration\net10.0\HomeInventory.Api.TestHost.dll"
$stdout_path = Join-Path ([System.IO.Path]::GetTempPath()) "home-inventory-openapi-$([guid]::NewGuid().ToString('N')).out.log"
$stderr_path = Join-Path ([System.IO.Path]::GetTempPath()) "home-inventory-openapi-$([guid]::NewGuid().ToString('N')).err.log"
$process = $null

try {
    dotnet build $project --configuration $Configuration -warnaserror --nologo
    if ($LASTEXITCODE -ne 0) {
        throw 'La compilación del host de exportación falló.'
    }

    if (-not (Test-Path $assembly)) {
        throw "No se encontró el host compilado en $assembly."
    }

    $process = Start-Process -FilePath 'dotnet' `
        -ArgumentList @($assembly, '--urls', $base_url, '--ContractExport', 'true') `
        -PassThru -NoNewWindow `
        -RedirectStandardOutput $stdout_path `
        -RedirectStandardError $stderr_path

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $ready = $false
    while (-not $ready -and (Get-Date) -lt $deadline) {
        $process.Refresh()
        if ($process.HasExited) {
            $details = Get-Content -Raw -ErrorAction SilentlyContinue $stderr_path
            throw "El host terminó antes de estar listo.`n$details"
        }

        try {
            $response = Invoke-WebRequest -Uri $health_url -UseBasicParsing -TimeoutSec 2
            $ready = $response.StatusCode -eq 200
        }
        catch {
            Start-Sleep -Milliseconds 500
        }
    }

    if (-not $ready) {
        throw "El host no respondió en $TimeoutSeconds segundos."
    }

    $document = Invoke-WebRequest -Uri $document_url -UseBasicParsing -TimeoutSec 10
    $json = $document.Content
    $parsed = $json | ConvertFrom-Json

    if (-not $parsed.openapi) {
        throw 'El documento no contiene la versión OpenAPI.'
    }

    if ($json -match '/test/') {
        throw 'El contrato contiene endpoints de prueba.'
    }

    $directory = Split-Path -Parent $output_path
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    [System.IO.File]::WriteAllText($output_path, $json, [System.Text.UTF8Encoding]::new($false))
    Write-Host "Contrato OpenAPI exportado en $output_path"
}
finally {
    if ($process) {
        $process.Refresh()
        if (-not $process.HasExited) {
            Stop-Process -Id $process.Id -Force
            $process.WaitForExit(5000) | Out-Null
        }
    }

    Remove-Item -Force -ErrorAction SilentlyContinue $stdout_path, $stderr_path
}
