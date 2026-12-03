<#
.SYNOPSIS
Applies PostgreSQL migrations and optionally creates the configured administrator.
.DESCRIPTION
Reads .env.render as data. Runs database commands locally because Render Free
does not provide a pre-deploy command or an interactive shell.
.EXAMPLE
.\scripts\Initialize-Database.ps1 -Seed
#>
[CmdletBinding()]
param(
    [string]$EnvironmentFile = (Join-Path $PSScriptRoot '..\.env.render'),
    [switch]$Seed
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $EnvironmentFile -PathType Leaf)) {
    throw 'Copy render.env.example to .env.render and fill the database and administrator settings first.'
}

$settings = @{}
$lineNumber = 0
foreach ($line in Get-Content -LiteralPath $EnvironmentFile -Encoding UTF8) {
    $lineNumber++
    $trimmed = $line.Trim()
    if ($trimmed.Length -eq 0 -or $trimmed.StartsWith('#')) { continue }
    if ($trimmed -notmatch '^([A-Za-z_][A-Za-z0-9_]*)=(.*)$') {
        throw "Invalid environment entry on line $lineNumber. Expected NAME=value."
    }
    $settingName = $Matches[1]
    $settingValue = $Matches[2].Trim()
    if ($settingValue.Length -ge 2 -and (
        ($settingValue.StartsWith('"') -and $settingValue.EndsWith('"')) -or
        ($settingValue.StartsWith("'") -and $settingValue.EndsWith("'")))) {
        $settingValue = $settingValue.Substring(1, $settingValue.Length - 2)
    }
    if ($settings.ContainsKey($settingName)) {
        throw "Duplicate environment setting: $settingName"
    }
    $settings[$settingName] = $settingValue
}

$connection = $settings['ConnectionStrings__DefaultConnection']
if ([string]::IsNullOrWhiteSpace($connection) -or $connection -match 'YOUR_') {
    throw 'Fill ConnectionStrings__DefaultConnection with the real PostgreSQL connection before running this script.'
}
if ($Seed) {
    if ([string]::IsNullOrWhiteSpace($settings['Seed__AdminEmail']) -or
        [string]::IsNullOrWhiteSpace($settings['Seed__AdminPassword']) -or
        $settings['Seed__AdminPassword'].Length -lt 12) {
        throw 'Fill Seed__AdminEmail and Seed__AdminPassword (at least 12 characters) before using -Seed.'
    }
}

# Keep the cloud database checks enabled and restore the caller's environment afterwards.
$settings['ASPNETCORE_ENVIRONMENT'] = 'Production'
$settings['DOTNET_ENVIRONMENT'] = 'Production'
$originalValues = @{}
$projectPath = Join-Path $PSScriptRoot '..\DocSecureV2.API\DocSecureV2.API.csproj'
try {
    foreach ($settingName in $settings.Keys) {
        $originalValues[$settingName] = [Environment]::GetEnvironmentVariable($settingName, 'Process')
        [Environment]::SetEnvironmentVariable($settingName, $settings[$settingName], 'Process')
    }

    Write-Output 'Applying database migrations...'
    & dotnet run --project $projectPath --configuration Release --no-launch-profile -- --migrate
    if ($LASTEXITCODE -ne 0) { throw 'Database migration failed. Seeding was not run.' }

    if ($Seed) {
        Write-Output 'Creating the configured administrator if it does not already exist...'
        & dotnet run --project $projectPath --configuration Release --no-launch-profile -- --seed
        if ($LASTEXITCODE -ne 0) { throw 'Database seed failed.' }
    }
    Write-Output 'Database initialization completed.'
}
finally {
    foreach ($settingName in $originalValues.Keys) {
        [Environment]::SetEnvironmentVariable($settingName, $originalValues[$settingName], 'Process')
    }
}
