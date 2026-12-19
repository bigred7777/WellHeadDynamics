<#
.SYNOPSIS
Rehearses a restore on a development machine, and clears up after itself.

.DESCRIPTION
For a development machine with its own SQL Server and a WellStrap development
database that has at least one dedicated tenant. It:

  1. backs up the central database and one dedicated tenant's database
     (copy-only backups, so no backup routine of your own is disturbed);
  2. checks that each backup file can be read back;
  3. restores both under new names ending _Rehearsal;
  4. runs the upgrade command's check against the restored central copy;
  5. drops the two copies and deletes the backup files, whether or not it
     worked.

It only ever restores to, or drops, a database whose name ends _Rehearsal,
and it will not start if a database with either of those names already
exists. Your own databases are read, never changed.

It signs in to SQL Server as you (Windows sign-in). It asks for no password
and handles none.

What step 4 proves: the restored central database opens, is at this
version, and each dedicated tenant's stored connection string can be read
with the development encryption passphrase. Each tenant's line is about the
tenant's ORIGINAL database, because that is where the stored connection
string still points; the restored tenant copy is proved by steps 2 and 3.

Run it from anywhere inside the repository:

    etc/scripts/rehearse-restore.ps1 -Central WellStrap -Tenant WellStrap_acme

Written for Windows PowerShell 5.1 and later. Needs sqlcmd and the .NET SDK.
See docs/operations/backup-and-restore.md.

.PARAMETER Central
The name of the central database on this machine.

.PARAMETER Tenant
The name of one dedicated tenant's database on this machine.

.PARAMETER Server
The SQL Server to use. By default, the one on this machine.
#>
param(
    [Parameter(Mandatory = $true)][string]$Central,
    [Parameter(Mandatory = $true)][string]$Tenant,
    [string]$Server = 'localhost'
)

$ErrorActionPreference = 'Stop'
$Ending = '_Rehearsal'

function Test-PlainName([string]$name) {
    # Letters, digits, underscore, hyphen and full stop only, so a name can be put between
    # square brackets or quotes in a statement and mean nothing else.
    return $name -match '^[A-Za-z0-9_.\-]+$'
}

function Assert-Rehearsal([string]$name) {
    if (-not (Test-PlainName $name) -or -not $name.EndsWith($Ending)) {
        throw "Refusing to touch '$name': its name does not end $Ending."
    }
}

function Invoke-Sql([string]$statement) {
    # -E: sign in as the person running this. -b: stop with an error code when a statement fails.
    $out = & sqlcmd -S $Server -E -C -b -h -1 -W -s '|' -Q ("SET NOCOUNT ON; " + $statement) 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "SQL Server said: $($out -join ' ')"
    }
    return @($out | ForEach-Object { "$_".Trim() } | Where-Object { $_ -ne '' })
}

function Test-Database([string]$name) {
    return (Invoke-Sql "SELECT COUNT(*) FROM sys.databases WHERE name = N'$name'")[0] -eq '1'
}

function Restore-Copy([string]$file, [string]$copy, [string]$dataFolder, [string]$logFolder) {
    Assert-Rehearsal $copy
    $moves = @()
    $n = 0
    foreach ($line in (Invoke-Sql "RESTORE FILELISTONLY FROM DISK = N'$file'")) {
        $columns = $line.Split('|')
        if ($columns.Count -lt 3) { continue }
        $logical = $columns[0].Trim()
        $type = $columns[2].Trim()
        if ($logical.Contains("'")) { throw 'A file inside the backup has a name this script will not use.' }
        $n++
        if ($type -eq 'L') {
            $target = Join-Path $logFolder ("{0}_{1}.ldf" -f $copy, $n)
        }
        else {
            $target = Join-Path $dataFolder ("{0}_{1}.mdf" -f $copy, $n)
        }
        $moves += "MOVE N'$logical' TO N'$target'"
    }
    if ($moves.Count -eq 0) { throw "The backup file's list of contents could not be read." }
    Invoke-Sql ("RESTORE DATABASE [$copy] FROM DISK = N'$file' WITH CHECKSUM, " + ($moves -join ', ')) | Out-Null
}

function Remove-Copy([string]$copy) {
    Assert-Rehearsal $copy
    if (Test-Database $copy) {
        Invoke-Sql "ALTER DATABASE [$copy] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$copy]" | Out-Null
    }
}

# A server may be given as machine\instance or machine,port; nothing else is let through.
foreach ($name in @($Central, $Tenant, ($Server -replace '[\\,]', ''))) {
    if (-not (Test-PlainName $name)) {
        Write-Host "'$name' has characters this script will not put into a statement."
        exit 2
    }
}
if ($Central -eq $Tenant) {
    Write-Host 'Give two different databases: the central one and one dedicated tenant''s.'
    exit 2
}
foreach ($tool in @('sqlcmd', 'dotnet')) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) {
        Write-Host "$tool was not found. Install it, then run this again."
        exit 2
    }
}

$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$centralCopy = $Central + $Ending
$tenantCopy = $Tenant + $Ending
$stamp = [Guid]::NewGuid().ToString('N')
$files = @()
$made = @()
$result = 1
$environmentBefore = $env:DOTNET_ENVIRONMENT
$connectionBefore = $env:ConnectionStrings__Default

try {
    foreach ($name in @($Central, $Tenant)) {
        if (-not (Test-Database $name)) { throw "There is no database named $name on $Server." }
    }
    foreach ($copy in @($centralCopy, $tenantCopy)) {
        Assert-Rehearsal $copy
        if (Test-Database $copy) {
            throw "A database named $copy already exists. This script will not touch it. Remove it yourself if it is left over, then run this again."
        }
    }

    # The server writes the files, so they go where the server is allowed to write.
    $backupFolder = (Invoke-Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000))")[0]
    $dataFolder = (Invoke-Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000))")[0]
    $logFolder = (Invoke-Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(4000))")[0]
    foreach ($folder in @($backupFolder, $dataFolder, $logFolder)) {
        if ([string]::IsNullOrWhiteSpace($folder) -or $folder -eq 'NULL' -or $folder.Contains("'")) {
            throw 'The server did not say where it keeps backups and database files.'
        }
    }

    $centralFile = Join-Path $backupFolder "wellstrap-rehearsal-$stamp-central.bak"
    $tenantFile = Join-Path $backupFolder "wellstrap-rehearsal-$stamp-tenant.bak"

    Write-Host "1. Backing up $Central and $Tenant..."
    $files += $centralFile
    Invoke-Sql "BACKUP DATABASE [$Central] TO DISK = N'$centralFile' WITH COPY_ONLY, INIT, CHECKSUM" | Out-Null
    $files += $tenantFile
    Invoke-Sql "BACKUP DATABASE [$Tenant] TO DISK = N'$tenantFile' WITH COPY_ONLY, INIT, CHECKSUM" | Out-Null

    Write-Host '2. Reading the backup files back...'
    Invoke-Sql "RESTORE VERIFYONLY FROM DISK = N'$centralFile' WITH CHECKSUM" | Out-Null
    Invoke-Sql "RESTORE VERIFYONLY FROM DISK = N'$tenantFile' WITH CHECKSUM" | Out-Null

    Write-Host "3. Restoring as $centralCopy and $tenantCopy..."
    $made += $centralCopy
    Restore-Copy $centralFile $centralCopy $dataFolder $logFolder
    $made += $tenantCopy
    Restore-Copy $tenantFile $tenantCopy $dataFolder $logFolder

    $tables = (Invoke-Sql "SELECT COUNT(*) FROM [$tenantCopy].sys.tables")[0]
    Write-Host "   $tenantCopy opened: $tables tables."

    Write-Host "4. Checking $centralCopy (nothing is changed)..."
    $env:DOTNET_ENVIRONMENT = 'Development'
    $env:ConnectionStrings__Default = "Server=$Server;Database=$centralCopy;Trusted_Connection=True;TrustServerCertificate=true"
    & dotnet run --project (Join-Path $repository 'src\WellheadDynamics.WellStrap.DbMigrator') -- --check
    $result = $LASTEXITCODE
}
catch {
    Write-Host $_.Exception.Message
    $result = 1
}
finally {
    if ($null -eq $environmentBefore) { Remove-Item Env:\DOTNET_ENVIRONMENT -ErrorAction SilentlyContinue } else { $env:DOTNET_ENVIRONMENT = $environmentBefore }
    if ($null -eq $connectionBefore) { Remove-Item Env:\ConnectionStrings__Default -ErrorAction SilentlyContinue } else { $env:ConnectionStrings__Default = $connectionBefore }

    Write-Host '5. Clearing up...'
    foreach ($copy in $made) {
        try { Remove-Copy $copy } catch { Write-Host "   $copy could not be removed: $($_.Exception.Message) Remove it yourself." }
    }
    foreach ($file in $files) {
        try {
            if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
        }
        catch {
            Write-Host "   A backup file could not be deleted; delete it yourself: $file"
        }
    }
}

if ($result -eq 0) {
    Write-Host 'The rehearsal passed: both backups were read back and restored, and the restored central database passed the check.'
}
else {
    Write-Host 'The rehearsal did not pass (see above).'
}

exit $result
