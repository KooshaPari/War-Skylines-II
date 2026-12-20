param(
    [string]$DataDir = (Join-Path $env:USERPROFILE 'AppData\LocalLow\Colossal Order\Cities Skylines II')
)

$ErrorActionPreference = 'Stop'

$localMods = @(
    '.WarSkylinesII',
    '.WsiiP1H'
)

function Get-ContentLoadPath([string]$dir) {
    return (Join-Path $dir 'content_load.json')
}

function ConvertTo-JsonStringLiteral([string]$value) {
    # JSON string body only: the caller supplies the surrounding quotes.
    return $value.Replace('\', '\\').Replace('"', '\"')
}

function Get-ParsedState([string]$path) {
    $raw = [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
    $data = $raw | ConvertFrom-Json
    if ($null -eq $data.enabledMods) { throw 'missing enabledMods' }
    $local = @($data.enabledMods | Where-Object { $_.path -notlike '*pdx_mods*' })
    $pdx = @($data.enabledMods | Where-Object { $_.path -like '*pdx_mods*' })
    return [pscustomobject]@{
        Raw = $raw
        Total = @($data.enabledMods).Count
        Local = $local.Count
        Pdx = $pdx.Count
    }
}

function Assert-State([string]$label, [object]$state, [int]$expectedTotal, [int]$expectedLocal) {
    $actualPdx = $state.Total - $state.Local
    if ($state.Total -ne $expectedTotal -or $state.Local -ne $expectedLocal -or $actualPdx -lt 0) {
        throw ($label + ': total=' + $state.Total + ' local=' + $state.Local + ' expected-total=' + $expectedTotal + ' expected-local=' + $expectedLocal)
    }
    # Reparse independently of the text edit and of the first parse.
    $null = [System.IO.File]::ReadAllText($global:repairTarget, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    Write-Output ($label + ': total=' + $state.Total + ' local=' + $state.Local)
}

$path = Get-ContentLoadPath $DataDir
if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw ('missing ' + $path) }
$global:repairTarget = $path

foreach ($name in $localMods) {
    $dirPath = Join-Path (Join-Path $DataDir 'Mods') $name
    if (-not (Test-Path -LiteralPath $dirPath -PathType Container)) { throw ('missing mod folder ' + $dirPath) }
}

$before = Get-ParsedState $path
Assert-State 'before' $before $before.Total $before.Local

$raw = $before.Raw
$p1 = '" }' + "`n" + ', ' + "`n" + '    { "path": "' + (ConvertTo-JsonStringLiteral ((Join-Path (Join-Path $DataDir 'Mods') '.WarSkylinesII').Replace('/', '\'))) + '" }'
$p2 = '" }' + "`n" + ', ' + "`n" + '    { "path": "' + (ConvertTo-JsonStringLiteral ((Join-Path (Join-Path $DataDir 'Mods') '.WsiiP1H').Replace('/', '\'))) + '" }'
$f1 = '" },' + "`n" + '    { "path": "' + (ConvertTo-JsonStringLiteral ((Join-Path (Join-Path $DataDir 'Mods') '.WarSkylinesII').Replace('/', '\'))) + '" }'
$f2 = '" },' + "`n" + '    { "path": "' + (ConvertTo-JsonStringLiteral ((Join-Path (Join-Path $DataDir 'Mods') '.WsiiP1H').Replace('/', '\'))) + '" }'
if ($raw.Contains($p1)) { $raw = $raw.Replace($p1, $f1) }
if ($raw.Contains($p2)) { $raw = $raw.Replace($p2, $f2) }
$insertLines = @()
foreach ($name in $localMods) {
    $escaped = ConvertTo-JsonStringLiteral ((Join-Path (Join-Path $DataDir 'Mods') $name).Replace('/', '\'))
    $entry = '    { "path": "' + $escaped + '" }'
    $compact = $entry.Replace(' ', '')
    if ($raw.Contains($compact)) { continue }
    if ($raw.Contains($entry)) { continue }
    $insertLines += $entry
}

if ($insertLines.Count -gt 0) {
    $needle = "  ]`n}"
    $matches = [regex]::Matches($raw, [regex]::Escape($needle))
    if ($matches.Count -ne 1) { throw ('expected exactly one array tail marker, found ' + $matches.Count) }

    $block = ($insertLines -join ",`n")
    $prefix = $raw.Substring(0, $matches[0].Index)
    if ($prefix.EndsWith(",`n")) { $block = $block + ",`n" } else { $block = ",`n" + $block }
    $raw = $raw.Insert($matches[0].Index, $block)
    [System.IO.File]::WriteAllText($path, $raw, (New-Object System.Text.UTF8Encoding($false)))
    Write-Output ('inserted=' + $insertLines.Count)
    foreach ($line in $insertLines) { Write-Output ('INSERTED ' + $line) }
} else {
    Write-Output 'inserted=0'
}

$after = Get-ParsedState $path
if ($after.Total -ne ($before.Total + $insertLines.Count)) { throw 'entry count did not increase by inserted count' }
if ($after.Local -ne ($before.Local + $insertLines.Count)) { throw 'local count did not increase by inserted count' }
if ($after.Pdx -ne $before.Pdx) { throw 'pdx entry count changed' }
Assert-State 'after' $after $after.Total $after.Local

if ($after.Local -lt 2) { throw 'local enablement still below 2' }
foreach ($line in $insertLines) {
    $p = $line
    if ($p -match '"path": "([^"]+)"') {
        $candidate = $Matches[1].Replace('\\', '\')
        if (-not (Test-Path -LiteralPath $candidate -PathType Container)) { throw ('inserted path does not exist: ' + $candidate) }
    }
}
Write-Output 'REPAIR-PASS'
