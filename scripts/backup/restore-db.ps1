<#
  Restores the Klarix dev database (.data\backend\klarix.db) from one of the backups the backend makes itself (SQLite backup function,
  every copy checked) in .backups\auto\sqlite.

  .\scripts\backup\restore-db.ps1                     lists the backups (newest first) and ends
  .\scripts\backup\restore-db.ps1 -Neueste            the newest backup of auto\recent
  .\scripts\backup\restore-db.ps1 -File <name|path>   a specific backup: a file name from the list, or any path
  .\scripts\backup\restore-db.ps1 -Yes                without the confirmation prompt

  Steps: stop the backend (only the backend) -> the backend's own "restore" command (safety copy of the current state into
  before-restore, the old -wal/-shm files removed, the backup put in place, rows per table printed) -> start the backend again. An older
  backup is lifted to the current schema by the next start. The frontend keeps running.
#>
param(
    [string]$File,
    [switch]$Neueste,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'dev-common.ps1')
Set-Location $script:RootDir
Use-RememberedPorts

Assert-DbProvider

$backups = @(Get-DevBackups)

if (-not $File -and -not $Neueste) {
    Write-Host ""
    Write-Host "Sicherungen der Entwicklungs-Datenbank ($(Get-SqliteBackupDir)):" -ForegroundColor Cyan
    if ($backups.Count -eq 0) {
        Write-Host "  Noch keine Sicherung. Das Backend legt die erste kurz nach dem Start an."
    }
    else {
        foreach ($backup in ($backups | Select-Object -First 25)) {
            Write-Host ("  {0,-34} {1,-18} {2,12:N0} Bytes  {3}" -f $backup.Name, $backup.Folder, $backup.Length, $backup.Time)
        }
        if ($backups.Count -gt 25) { Write-Host "  ... und $($backups.Count - 25) aeltere" }
        Write-Host ""
        Write-Host "Zurueckspielen: .\scripts\backup\restore-db.ps1 -File <Name>   oder   -Neueste"
    }
    exit 0
}

# --- which backup ----------------------------------------------------------------------------------------------------------
if ($Neueste) {
    $latest = $backups | Where-Object { $_.Folder -eq 'auto\recent' } | Select-Object -First 1
    if (-not $latest) { throw "Keine Sicherung in $(Join-Path (Get-SqliteBackupDir) 'auto\recent') gefunden - mit -File <Name> eine andere angeben." }
    $File = $latest.Path
}
elseif (-not (Test-Path -LiteralPath $File)) {
    # A bare file name from the list: look it up in every backup folder
    $byName = @($backups | Where-Object { $_.Name -eq $File })
    if ($byName.Count -eq 0) { throw "Sicherung nicht gefunden: $File (Liste: .\scripts\backup\restore-db.ps1)" }
    $File = $byName[0].Path
}
$File = (Resolve-Path -LiteralPath $File).Path
$item = Get-Item -LiteralPath $File

Write-Host "Wiederherstellung aus: $File" -ForegroundColor Cyan
Write-Host ("  {0:N0} Bytes, Stand {1}" -f $item.Length, $item.LastWriteTime)
Write-Host "  Ziel: $(Get-DatabaseFile) (wird ersetzt; der jetzige Stand wird vorher nach before-restore gesichert)" -ForegroundColor Yellow
if (-not $Yes) {
    $answer = Read-Host "Fortfahren? (j/N)"
    if ($answer -notmatch '^(j|ja|y|yes)$') { Write-Host "Abgebrochen."; exit 1 }
}

# --- stop the backend (only the backend; a second Klarix process on the data folder is refused by the lock file) ---------------
$backendWasRunning = [bool](Get-PortOwner $script:Ports['backend'])
if ($backendWasRunning) { Stop-DevProcess 'backend' }
if (Get-PortOwner $script:Ports['backend']) { throw "Port $($script:Ports['backend']) ist noch belegt; das Backend laeuft weiter und haelt die Sperrdatei. Bitte zuerst .\start.ps1 stop." }

# --- restore ----------------------------------------------------------------------------------------------------------------------
Write-Step "Spiele die Sicherung ein (Befehl restore des Backends)..."
$code = Invoke-DevBackendCommand @('restore', $File)

if ($backendWasRunning) {
    Write-Step "Starte das Backend wieder (wendet fehlende Migrationen an)..."
    Set-PortEnvironment
    Start-DevBackend
    if (-not (Wait-DevBackend 240)) { Show-LogTail 'backend'; throw "Das Backend antwortet nach der Wiederherstellung nicht. Details: .\start.ps1 logs" }
}

if ($code -ne 0) { throw "Die Wiederherstellung ist fehlgeschlagen (Exit Code $code); die Meldung steht oben. Die Datenbank wurde nicht ersetzt." }
Write-Ok "Fertig."
