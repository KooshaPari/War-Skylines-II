# Verifies that the merged 0.2.0 assembly actually loaded inside the game.
# Exit 0 = merged load proven, exit 1 = not proven yet, exit 2 = contradicting evidence.
#
# Evidence comes from the single mod folder, because the merge routes every log there:
#   Mods\WarSkylinesII\guard.log   patched method count must be 4
#   Mods\WarSkylinesII\p1h.log     fixture must be 8 lines / 2 accepted / 1 replayed / 5 rejected
#   Player.log                     no CRITICAL, NullReference, InvalidProgram or MissedDependencies
param(
    [string]$Mods = (Join-Path $env:USERPROFILE 'AppData\LocalLow\Colossal Order\Cities Skylines II\Mods'),
    [string]$PlayerLog = (Join-Path $env:USERPROFILE 'AppData\LocalLow\Colossal Order\Cities Skylines II\Player.log')
)

$modDir = Join-Path $Mods 'WarSkylinesII'
$guardLog = Join-Path $modDir 'guard.log'
$p1hLog = Join-Path $modDir 'p1h.log'
$fail = $false
$contradiction = $false

function Report([string]$name, [bool]$ok, [string]$detail) {
    $tag = if ($ok) { 'PASS' } else { 'WAIT' }
    Write-Host ("{0}  {1}  {2}" -f $tag, $name, $detail)
}

$guardExists = Test-Path $guardLog
Report 'guard.log in merged folder' $guardExists $(if ($guardExists) { $guardLog } else { 'absent' })
if (-not $guardExists) { $fail = $true }

$patched = $null
if ($guardExists) {
    $line = Select-String -Path $guardLog -Pattern 'patched method count:\s*(\d+)' | Select-Object -Last 1
    if ($line) { $patched = [int]$line.Matches[0].Groups[1].Value }
    Report 'four prefixes active' ($patched -eq 4) ("patched method count = " + $patched)
    if ($patched -ne 4) {
        if ($patched -gt 0) { $contradiction = $true }
        $fail = $true
    }
    $errors = Select-String -Path $guardLog -Pattern 'patch-failed|OnLoad-ERROR'
    Report 'no patch failures' (-not $errors) ($(if ($errors) { $errors[-1].Line.Trim() } else { 'none' }))
    if ($errors) { $contradiction = $true; $fail = $true }
}

$p1hExists = Test-Path $p1hLog
Report 'p1h.log in merged folder' $p1hExists $(if ($p1hExists) { $p1hLog } else { 'absent' })
if (-not $p1hExists) { $fail = $true }

if ($p1hExists) {
    $fx = Select-String -Path $p1hLog -Pattern 'fixture source=.*accepted=(\d+) replayed=(\d+) rejected=(\d+) lines=(\d+)' | Select-Object -Last 1
    if ($fx) {
        $accepted = $fx.Matches[0].Groups[1].Value
        $replayed = $fx.Matches[0].Groups[2].Value
        $rejected = $fx.Matches[0].Groups[3].Value
        $lines = $fx.Matches[0].Groups[4].Value
        $ok = ($accepted -eq '2' -and $replayed -eq '1' -and $rejected -eq '5' -and $lines -eq '8')
        Report 'fixture semantics match offline' $ok ("accepted=$accepted replayed=$replayed rejected=$rejected lines=$lines")
        if (-not $ok) { $contradiction = $true; $fail = $true }
    }
    else {
        Report 'fixture semantics match offline' $false 'no fixture line yet'
        $fail = $true
    }

    $sys = Select-String -Path $p1hLog -Pattern 'system-registered' | Select-Object -Last 1
    Report 'hosted systems registered' ([bool]$sys) $(if ($sys) { $sys.Line.Trim() } else { 'none' })
    if (-not $sys) { $fail = $true }
}

if (Test-Path $PlayerLog) {
    $bad = Select-String -Path $PlayerLog -Pattern '\[CRITICAL\]|NullReferenceException|InvalidProgramException|MissedDependenciesError'
    Report 'no crash markers in Player.log' (-not $bad) $(if ($bad) { "count=" + @($bad).Count } else { 'none' })
    if ($bad) { $contradiction = $true; $fail = $true }
}

# The two retired entries must be gone once retirement is executed.
foreach ($stale in @('WsiiGuard', 'WsiiP1H')) {
    $still = Test-Path (Join-Path $Mods $stale)
    if ($still) { Write-Host ("NOTE  superseded folder still present: {0}" -f $stale) }
}

if ($contradiction) { Write-Host 'RESULT: CONTRADICTION - roll back using archive\WarSkylinesII-0.1.1.47-shipped.dll'; exit 2 }
if ($fail) { Write-Host 'RESULT: NOT PROVEN YET - merged assembly has not loaded cleanly'; exit 1 }
Write-Host 'RESULT: MERGED LOAD PROVEN - safe to execute RETIREMENT.md'
exit 0
