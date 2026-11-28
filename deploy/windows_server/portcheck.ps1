<#
.SYNOPSIS
    Checks a TCP port for the Klarix installer with a real bind (never a lookup alone).
.DESCRIPTION
    Writes KEY=VALUE lines to -OutFile:
      STATUS   free | taken | invalid | excluded | own
      HOLDER   name of the program that holds the port (when taken and readable)
      HOLDERPID, HOLDERPATH
      SUGGEST  next port that a real bind accepts (same limits as the input), empty if none was found
      EXCLUDED one line per excluded range "start-end" (only with -ListExcluded)
    Valid ports are 1024-65535 and not in the Windows excluded port ranges
    (netsh interface ipv4 show excludedportrange protocol=tcp). Suggestions stay below the dynamic
    range (49152-65535) when possible.
.PARAMETER Port
    The port to check.
.PARAMETER OwnSite
    Names of the IIS sites of Klarix itself, comma separated (the current name and the one before the rename). A port one of them
    already holds (upgrade) counts as "own", not as taken.
.PARAMETER SitePorts
    Only for tests: "port=site;port=site" replaces the lookup in IIS.
.PARAMETER ListExcluded
    Only write the excluded ranges.
#>
param(
    [int]    $Port = 0,
    [string] $OutFile,
    [string[]] $OwnSite = @('Klarix', 'Fluxo'),
    [string] $SitePorts,
    [switch] $ListExcluded
)
$ErrorActionPreference = 'Stop'
$out = [System.Collections.Generic.List[string]]::new()
# "-File" hands a comma list over as one string, so every entry is split here
$ownSites = @($OwnSite | ForEach-Object { "$_" -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

function Get-ExcludedRanges {
    $ranges = @()
    try {
        $text = & netsh interface ipv4 show excludedportrange protocol=tcp 2>$null
        foreach ($line in $text) {
            if ($line -match '^\s*(\d+)\s+(\d+)') { $ranges += , @([int]$Matches[1], [int]$Matches[2]) }
        }
    } catch { }
    return $ranges
}

function Test-Excluded([int] $p, $ranges) {
    foreach ($r in $ranges) { if ($p -ge $r[0] -and $p -le $r[1]) { return $true } }
    return $false
}

# A real bind on the wildcard addresses, which is what an IIS binding "*:<port>" listens on.
function Test-Bind([int] $p) {
    foreach ($addr in @([System.Net.IPAddress]::Any, [System.Net.IPAddress]::IPv6Any)) {
        if ($addr.AddressFamily -eq 'InterNetworkV6' -and -not [System.Net.Sockets.Socket]::OSSupportsIPv6) { continue }
        $l = $null
        try {
            $l = [System.Net.Sockets.TcpListener]::new($addr, $p)
            $l.ExclusiveAddressUse = $true
            $l.Start()
        } catch {
            return $false
        } finally {
            if ($l) { try { $l.Stop() } catch { } }
        }
    }
    return $true
}

function Get-IisSitePorts {
    $map = @{}
    if ($SitePorts) {
        foreach ($pair in ($SitePorts -split ';')) {
            $kv = $pair -split '=', 2
            if ($kv.Count -eq 2) { $map[[int]$kv[0]] = $kv[1] }
        }
        return $map
    }
    try {
        Import-Module WebAdministration -ErrorAction Stop
        foreach ($b in Get-WebBinding) {
            $parts = $b.bindingInformation.Split(':')
            if ($parts.Count -ge 2) {
                $site = ($b.ItemXPath -replace ".*@name='([^']*)'.*", '$1')
                $map[[int]$parts[1]] = $site
            }
        }
    } catch { }
    return $map
}

try {
    $excluded = Get-ExcludedRanges
    if ($ListExcluded) {
        foreach ($r in $excluded) { $out.Add("EXCLUDED=$($r[0])-$($r[1])") }
    } else {
        $sites = Get-IisSitePorts
        if ($Port -lt 1024 -or $Port -gt 65535) {
            $out.Add('STATUS=invalid')
        } elseif (Test-Excluded $Port $excluded) {
            $out.Add('STATUS=excluded')
        } elseif ($sites.ContainsKey($Port) -and ($ownSites -contains $sites[$Port])) {
            $out.Add('STATUS=own')
        } elseif (Test-Bind $Port) {
            $out.Add('STATUS=free')
        } else {
            $out.Add('STATUS=taken')
            $holder = $null
            if ($sites.ContainsKey($Port)) {
                $out.Add("HOLDER=IIS-Site $($sites[$Port])")
            }
            try {
                $conn = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction Stop | Select-Object -First 1
                $procId = [int]$conn.OwningProcess
                $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$procId" -ErrorAction SilentlyContinue
                $name = if ($proc) { $proc.Name } else { "PID $procId" }
                if (-not $sites.ContainsKey($Port)) { $out.Add("HOLDER=$name") }
                $out.Add("HOLDERPID=$procId")
                if ($proc -and $proc.ExecutablePath) { $out.Add("HOLDERPATH=$($proc.ExecutablePath)") }
            } catch { }
        }
        if ($out -contains 'STATUS=taken' -or $out -contains 'STATUS=invalid' -or $out -contains 'STATUS=excluded') {
            $start = if ($Port -ge 1024 -and $Port -lt 49151) { $Port + 1 } else { 8080 }
            $suggest = ''
            foreach ($p in ($start..49151) + (1024..($start - 1))) {
                if ($p -lt 1024) { continue }
                if (-not (Test-Excluded $p $excluded) -and -not $sites.ContainsKey($p) -and (Test-Bind $p)) { $suggest = "$p"; break }
            }
            $out.Add("SUGGEST=$suggest")
        }
    }
} catch {
    $out.Add('STATUS=error')
    $out.Add("ERROR=$($_.Exception.Message)")
}

if ($OutFile) { [IO.File]::WriteAllLines($OutFile, $out) } else { $out }
