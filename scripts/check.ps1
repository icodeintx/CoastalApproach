$ErrorActionPreference = 'Stop'
$previousCliHome = $env:DOTNET_CLI_HOME
$previousTelemetry = $env:DOTNET_CLI_TELEMETRY_OPTOUT
$previousFirstRun = $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE
$previousToolsPath = $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH
$previousCertificate = $env:DOTNET_GENERATE_ASPNET_CERTIFICATE
try {
    $env:DOTNET_CLI_HOME = Join-Path (Split-Path $PSScriptRoot -Parent) 'Artifacts/dotnet-home'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    Push-Location (Split-Path $PSScriptRoot -Parent)
    try {
        dotnet run --project tests/ATC.Core.Checks --configuration Release
        if ($LASTEXITCODE -ne 0) { throw 'ATC core verification failed.' }
    }
    finally { Pop-Location }
}
finally {
    $env:DOTNET_CLI_HOME = $previousCliHome
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = $previousTelemetry
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = $previousFirstRun
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = $previousToolsPath
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = $previousCertificate
}
