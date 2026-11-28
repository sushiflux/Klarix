<#
.SYNOPSIS
    Installer test for the port check: occupies a port first and checks what portcheck.ps1 reports.
.DESCRIPTION
    Covers the cases of the rule for shipped builds: free, taken by a foreign program (with holder and a proposed
    free port), invalid input and an excluded range. Exits with 1 on the first failed check.
    Run on Windows: powershell -File deploy\windows_server\tests\Test-PortCheck.ps1
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$check = Join-Path (Split-Path -Parent $PSScriptRoot) 'portcheck.ps1'
$failed = 0

function Run-Check([int] $port, [switch] $list, [string[]] $extra = @()) {
    $out = Join-Path $env:TEMP ('portcheck-' + [guid]::NewGuid().ToString('N') + '.out')
    $psArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $check, '-OutFile', $out)
    if ($list) { $psArgs += '-ListExcluded' } else { $psArgs += @('-Port', $port) }
    $psArgs += $extra
    & powershell.exe @psArgs | Out-Null
    $map = @{}
    foreach ($line in [IO.File]::ReadAllLines($out)) { $i = $line.IndexOf('='); if ($i -gt 0) { $map[$line.Substring(0, $i)] = $line.Substring($i + 1) } }
    Remove-Item $out -Force
    return $map
}

function Assert-That([bool] $condition, [string] $message) {
    if ($condition) { Write-Host "  ok   $message" } else { Write-Host "  FAIL $message"; $script:failed++ }
}

# a port nobody holds: let the OS pick one, release it, check it
$probe = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, 0)
$probe.Start(); $freePort = ($probe.LocalEndpoint).Port; $probe.Stop()
$r = Run-Check $freePort
Assert-That ($r['STATUS'] -eq 'free' -or $r['STATUS'] -eq 'excluded') "free port $freePort is accepted (got $($r['STATUS']))"

# a port held by this process: taken, with holder, pid and a proposal that really is free
$holder = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, 0)
$holder.Start()
$takenPort = ($holder.LocalEndpoint).Port
try {
    if ($takenPort -ge 1024) {
        $r = Run-Check $takenPort
        Assert-That ($r['STATUS'] -eq 'taken') "taken port $takenPort is refused (got $($r['STATUS']))"
        Assert-That ($r['HOLDERPID'] -eq "$PID") "the holder is named by its pid (got $($r['HOLDERPID']), expected $PID)"
        Assert-That ($r.ContainsKey('HOLDER') -and $r['HOLDER'].Length -gt 0) 'the holder program is named'
        Assert-That ($r['SUGGEST'] -match '^\d+$' -and [int]$r['SUGGEST'] -ne $takenPort) "a free port is proposed (got '$($r['SUGGEST'])')"

        # The port is held by an IIS site (simulated through -SitePorts): of Klarix itself, under either name, it is "own" (upgrade);
        # of any other site, or when only the current name is listed, it stays taken.
        $own = @('-OwnSite', 'Klarix,Fluxo')
        $r = Run-Check $takenPort -extra ($own + @('-SitePorts', "$takenPort=Klarix"))
        Assert-That ($r['STATUS'] -eq 'own') "a port held by the site Klarix is own (got $($r['STATUS']))"
        $r = Run-Check $takenPort -extra ($own + @('-SitePorts', "$takenPort=Fluxo"))
        Assert-That ($r['STATUS'] -eq 'own') "a port held by the former site Fluxo is own (got $($r['STATUS']))"
        $r = Run-Check $takenPort -extra ($own + @('-SitePorts', "$takenPort=Other"))
        Assert-That ($r['STATUS'] -eq 'taken' -and $r['HOLDER'] -eq 'IIS-Site Other') "a port held by a foreign site is taken (got $($r['STATUS']) / $($r['HOLDER']))"
        $r = Run-Check $takenPort -extra @('-OwnSite', 'Klarix', '-SitePorts', "$takenPort=Fluxo")
        Assert-That ($r['STATUS'] -eq 'taken') "with only Klarix listed the site Fluxo is not own (got $($r['STATUS']))"
    }
} finally { $holder.Stop() }

# invalid input
foreach ($p in 0, 80, 1023, 65536) {
    $r = Run-Check $p
    Assert-That ($r['STATUS'] -eq 'invalid') "port $p is invalid (got $($r['STATUS']))"
}

# an excluded range (only when this machine has one at or above 1024)
$ranges = Run-Check 0 -list
$excluded = $ranges.GetEnumerator() | Where-Object { $_.Key -eq 'EXCLUDED' } | ForEach-Object { $_.Value } | Where-Object { [int]($_.Split('-')[0]) -ge 1024 } | Select-Object -First 1
if ($excluded) {
    $p = [int]$excluded.Split('-')[0]
    $r = Run-Check $p
    Assert-That ($r['STATUS'] -eq 'excluded') "port $p of an excluded range is refused (got $($r['STATUS']))"
} else {
    Write-Host '  skip no excluded range at or above 1024 on this machine'
}

if ($failed -gt 0) { Write-Host "$failed check(s) failed"; exit 1 }
Write-Host 'all port checks passed'
