<#
.SYNOPSIS
Runs the upgrade command against a hosted database.

.DESCRIPTION
Builds the upgrade command into a temporary folder outside the repository,
gives it your production settings file, asks for the host administrator's
password, runs it, and removes the folder again whether or not it worked.

The password is asked for without being shown. It is handed to the upgrade
command for that one run and is not written to any file or printed. The
upgrade command needs it on every run and never changes a password that
already exists.

Run it from anywhere inside the repository:

    etc/scripts/upgrade-hosted-database.ps1

Written for Windows PowerShell 5.1 and later. See
docs/operations/deploying-to-shared-hosting.md.

With -Check nothing is changed: every database is looked at and reported
on, and no password is asked for. Use it after restoring a backup. See
docs/operations/backup-and-restore.md.

    etc/scripts/upgrade-hosted-database.ps1 -Check

.PARAMETER Check
Check every database and change none.

.PARAMETER SettingsFile
Your production settings file. By default, the one beside the site's
project: src/WellheadDynamics.WellStrap.HttpApi.Host/appsettings.Production.json
#>
param(
    [string]$SettingsFile,
    [switch]$Check
)

$ErrorActionPreference = 'Stop'

$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $SettingsFile) {
    $SettingsFile = Join-Path $repository 'src\WellheadDynamics.WellStrap.HttpApi.Host\appsettings.Production.json'
}

if (-not (Test-Path -LiteralPath $SettingsFile -PathType Leaf)) {
    Write-Host "The settings file was not found: $SettingsFile. Give its place with -SettingsFile."
    exit 2
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'The .NET SDK was not found. Install it, then run this again.'
    exit 2
}

$folder = Join-Path ([IO.Path]::GetTempPath()) ("wellstrap-upgrade-" + [Guid]::NewGuid().ToString('N'))
$environmentBefore = $env:DOTNET_ENVIRONMENT
$result = 1
$bstr = [IntPtr]::Zero

try {
    New-Item -ItemType Directory -Path $folder | Out-Null

    Write-Host 'Building the upgrade command...'
    & dotnet publish (Join-Path $repository 'src\WellheadDynamics.WellStrap.DbMigrator') -c Release -o $folder --nologo -v quiet
    if ($LASTEXITCODE -ne 0) {
        throw 'The upgrade command could not be built.'
    }

    Copy-Item -LiteralPath $SettingsFile -Destination (Join-Path $folder 'appsettings.Production.json')

    if (-not $Check) {
        $password = Read-Host -AsSecureString 'Host administrator password'
        $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($password)
        $env:Seed__AdminPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    }
    $env:DOTNET_ENVIRONMENT = 'Production'

    Push-Location $folder
    try {
        if ($Check) {
            & dotnet WellheadDynamics.WellStrap.DbMigrator.dll --check
        }
        else {
            & dotnet WellheadDynamics.WellStrap.DbMigrator.dll
        }
        $result = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
}
catch {
    Write-Host $_.Exception.Message
    $result = 1
}
finally {
    Remove-Item Env:\Seed__AdminPassword -ErrorAction SilentlyContinue
    if ($null -eq $environmentBefore) {
        Remove-Item Env:\DOTNET_ENVIRONMENT -ErrorAction SilentlyContinue
    }
    else {
        $env:DOTNET_ENVIRONMENT = $environmentBefore
    }

    if ($bstr -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }

    if (Test-Path -LiteralPath $folder) {
        Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($Check) {
    if ($result -eq 0) {
        Write-Host 'Every database passed the check. Nothing was changed.'
    }
    else {
        Write-Host 'The check found something wrong (see above). Nothing was changed.'
    }
}
elseif ($result -eq 0) {
    Write-Host 'The hosted database is up to date.'
}
else {
    Write-Host 'The upgrade command stopped with an error (see above). Nothing was left behind.'
}

exit $result
