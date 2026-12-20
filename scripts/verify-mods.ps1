# Verifies the deployed mod set in the real game, one command, no assumptions.
# Exit 0 = all checks pass, 1 = not proven yet, 2 = contradicting evidence (roll back / fix).
#
# Topology as of 2026-12-01 after the 0.2.0 rollback:
#   Mods\.WarSkylinesII  vendor 0.1.1.50 binary, untouched (sha a4c89aac)
#   Mods\WsiiGuard       narrow four-prefix structural guard (runtime-selected Harmony.Patch,
#                        retry on AppDomain.AssemblyLoad when WarSkylinesII is not loaded yet)
#   Mods\.WsiiP1H        P1H probe host (dot-prefixed live install)
param(
    [string]$Mods = (Join-Path $env:USERPROFILE 'AppData\LocalLow\Colossal Order\Cities Skylines II\Mods'),
    [string]$PlayerLog = (Join-Path $env:USERPROFILE 'AppData\LocalLow\Colossal Order\Cities Skylines II\Player.log'),
    [string]$FreshAfterUtc = '2026-12-03T00:00:00Z',
    [string]$ExpectedWsiiSha = 'A4C89AAC1972CABD8ECFF1E8A7B2B117816252FE5E0A0E83FB8F7956A5A08252'
)

$fail = $false
$contradiction = $false

function Report([string]$name, [bool]$ok, [string]$detail) {
    $tag = if ($ok) { 'PASS' } else { 'WAIT' }
    Write-Host ("{0}  {1}  {2}" -f $tag, $name, $detail)
}

function Bad([string]$name, [string]$detail) {
    Write-Host ("FAIL  {1}  {0}" -f $name, $detail)
    $script:contradiction = $true
    $script:fail = $true
}

# 1. The vendor binary must be the shipped one, not a source build from the stale archive.
$wsii = Join-Path $Mods '.WarSkylinesII\WarSkylinesII.dll'
if (Test-Path $wsii) {
    $raw = & certutil -hashfile $wsii SHA256
    $shaText = (($raw | Select-Object -Skip 1 -First 1) -replace '\s', '').ToUpperInvariant()

    if ($shaText -eq $ExpectedWsiiSha) {
        Report 'WarSkylinesII is the shipped binary' $true ($shaText.Substring(0, 16))
    }
    else {
        Bad 'WarSkylinesII binary differs from shipped' ("sha=" + $shaText.Substring(0, 16) + ' size=' + (Get-Item $wsii).Length)
    }
}
else {
    Bad 'WarSkylinesII binary' 'missing'
}

# 2. Guard must reach all four targets. The guard now ships inside the companion assembly, so its
#    log lives in Mods\.WsiiP1H\guard.log; the old standalone path is kept as a fallback.
$guardLog = Join-Path $Mods '.WsiiP1H\guard.log'
if (-not (Test-Path $guardLog)) { $guardLog = Join-Path $Mods 'WsiiGuard\guard.log' }
if (Test-Path $guardLog) {
    $countLine = Select-String -Path $guardLog -Pattern 'patched method count:\s*(\d+)' | Select-Object -Last 1
    $count = if ($countLine) { [int]$countLine.Matches[0].Groups[1].Value } else { $null }
    Report 'guard patched all four targets' ($count -eq 4) ("patched method count = " + $count)

    if ($count -ne 4) {
        if ($count -and $count -gt 0) { Bad 'guard partial coverage' ("only " + $count + " of 4 structural methods skipped") }
        $fail = $true
    }

    $retry = Select-String -Path $guardLog -Pattern 'trigger=' | Select-Object -Last 1
    Report 'guard retry path exercised' ([bool]$retry) $(if ($retry) { $retry.Line.Trim() } else { 'no trigger line' })

    $harmony = Select-String -Path $guardLog -Pattern 'runtime harmony:' | Select-Object -Last 1
    Report 'guard logged runtime Harmony' ([bool]$harmony) $(if ($harmony) { $harmony.Line.Trim() } else { 'none' })

    $errs = Select-String -Path $guardLog -Pattern 'patch-failed|OnLoad-ERROR|MissingMethodException'
    if ($errs) { Bad 'guard reported errors' $errs[-1].Line.Trim() }
}
else {
    Report 'guard log' $false 'absent'
    $fail = $true
}

# 3. P1H fixture semantics must match the offline suite.
$p1hLog = Join-Path $Mods '.WsiiP1H\p1h.log'
if (Test-Path $p1hLog) {
    $fx = Select-String -Path $p1hLog -Pattern 'fixture source=.*accepted=(\d+) replayed=(\d+) rejected=(\d+) lines=(\d+)' | Select-Object -Last 1
    if ($fx) {
        $a = $fx.Matches[0].Groups[1].Value
        $r = $fx.Matches[0].Groups[2].Value
        $j = $fx.Matches[0].Groups[3].Value
        $l = $fx.Matches[0].Groups[4].Value
        $ok = ($a -eq '2' -and $r -eq '1' -and $j -eq '5' -and $l -eq '8')
        Report 'P1H fixture semantics' $ok ("accepted=$a replayed=$r rejected=$j lines=$l")
        if (-not $ok) { Bad 'P1H fixture mismatch' "accepted=$a replayed=$r rejected=$j lines=$l" }
    }
    else {
        Report 'P1H fixture semantics' $false 'no fixture line yet'
        $fail = $true
    }
}
else {
    Report 'P1H log' $false 'absent'
    $fail = $true
}

# 4. No crash markers.
if (Test-Path $PlayerLog) {
    $bad = Select-String -Path $PlayerLog -Pattern '\[CRITICAL\]|NullReferenceException|InvalidProgramException|MissedDependenciesError'
    Report 'no crash markers in Player.log' (-not $bad) $(if ($bad) { 'count=' + @($bad).Count } else { 'none' })
    if ($bad) { $script:contradiction = $true; $fail = $true }
}

# 5. Explicitly fail if a source-built WSII is present, because it lacks GroundIntegration.
if (Test-Path $wsii) {
    $bytes = [IO.File]::ReadAllBytes($wsii)
    $text = [Text.Encoding]::UTF8.GetString($bytes)
    $hasGround = $text.Contains('GroundInvasionSystem')
    Report 'shipped binary retains GroundInvasion' $hasGround $(if ($hasGround) { 'present' } else { 'ABSENT - stale source build deployed' })
    if (-not $hasGround) { $script:contradiction = $true; $fail = $true }
}

# 6. In-city acceptance: the probe must actually tick from GameSimulation, which only happens when a
#    city is loaded and the simulation advances. LateUpdate heartbeats alone prove the mod is invoked,
#    not that the simulation runs.
if (Test-Path $p1hLog) {
    $fresh = @(Select-String -Path $p1hLog -Pattern '^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z).*heartbeat phase=GameSimulation ticks=(\d+)' |
        Where-Object { [DateTimeOffset]::Parse($_.Matches[0].Groups[1].Value) -ge [DateTimeOffset]::Parse($FreshAfterUtc) })
    if ($fresh.Count -gt 0) {
        $tick = $fresh[-1].Matches[0].Groups[2].Value
        Report 'in-city simulation ticks after fix' $true ("last GameSimulation tick = " + $tick)
    }
    else {
        Report 'in-city simulation ticks after fix' $false ('none after ' + $FreshAfterUtc + ': fix not yet exercised in a live city load')
        $fail = $true
    }
}

if ($contradiction) { Write-Host 'RESULT: CONTRADICTION'; exit 2 }
if ($fail) { Write-Host 'RESULT: NOT PROVEN YET'; exit 1 }
Write-Host 'RESULT: MOD SET VERIFIED'
exit 0
