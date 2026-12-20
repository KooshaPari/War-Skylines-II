# Self-test for the local enablement repair. Uses only scratch fixtures and never edits the game file.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$base = $env:KCODE_SCRATCH_DIR
if (-not $base) { $base = $env:TEMP }
$scratch = Join-Path $base 'wsii-local-enablement-selftest'
if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }
New-Item -ItemType Directory -Path $scratch -Force | Out-Null

$failures = 0
function Expect([string]$name, [object]$condition) {
    $ok = [bool]$condition
    if ($ok) { Write-Output ('ok   ' + $name) }
    else { Write-Output ('FAIL ' + $name); $script:failures++ }
}

function MakeFixture([string]$dir, [int]$pdxCount, [int]$localCount) {
    New-Item -ItemType Directory -Path (Join-Path $dir 'Mods\.WarSkylinesII') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $dir 'Mods\.WsiiP1H') -Force | Out-Null
    $lines = @('{', '  "disabledDLC": [],', '  "enabledMods": [')
    $entries = @()
    for ($i = 1; $i -le $pdxCount; $i++) {
        $entries += '    { "path": "C:\\Users\\koosh\\AppData\\LocalLow\\Colossal Order\\Cities Skylines II\\.cache\\Mods\\pdx_mods\\' + $i + '" }'
    }
    for ($i = 1; $i -le $localCount; $i++) {
        $entries += '    { "path": "C:\\Users\\koosh\\AppData\\LocalLow\\Colossal Order\\Cities Skylines II\\Mods\\OtherLocal' + $i + '" }'
        New-Item -ItemType Directory -Path (Join-Path $dir ('Mods\OtherLocal' + $i)) -Force | Out-Null
    }
    $lines += ($entries -join ",`n")
    $lines += '  ]'
    $lines += '}'
    [System.IO.File]::WriteAllText((Join-Path $dir 'content_load.json'), ($lines -join "`n"), (New-Object System.Text.UTF8Encoding($false)))
}

function RunRepair([string]$dir) {
    $out = @(& powershell -NoProfile -ExecutionPolicy Bypass -Command "& { `$ErrorActionPreference='Stop'; & '$(Join-Path $PSScriptRoot 'repair-local-enablement.ps1')' -DataDir '$dir' } 2>`$null")
    $code = $LASTEXITCODE
    return @($code, $out)
}

# Case 1: launcher-rewritten file with only PDX entries gets both local entries appended.
$case1 = Join-Path $scratch 'case1'
New-Item -ItemType Directory -Path $case1 -Force | Out-Null
MakeFixture $case1 3 0
$beforeRaw = [System.IO.File]::ReadAllText((Join-Path $case1 'content_load.json'))
$result1 = RunRepair $case1
$exit1 = [int]$result1[0]
$afterRaw1 = [System.IO.File]::ReadAllText((Join-Path $case1 'content_load.json'))
$data1 = $afterRaw1 | ConvertFrom-Json
Expect 'insert-case-exit-0' ($exit1 -eq 0)
Expect 'insert-case-total-5' (@($data1.enabledMods).Count -eq 5)
Expect 'insert-case-local-2' (@($data1.enabledMods | Where-Object { $_.path -notlike '*pdx_mods*' }).Count -eq 2)
Expect 'insert-case-pdx-unchanged' (@($data1.enabledMods | Where-Object { $_.path -like '*pdx_mods*' }).Count -eq 3)
Expect 'insert-case-preserves-prefix' ($afterRaw1.StartsWith($beforeRaw.Substring(0, $beforeRaw.Length - 5)))
Expect 'insert-case-wsii-paths' ((@($data1.enabledMods | Where-Object { $_.path -like '*Mods*' -and $_.path -notlike '*pdx_mods*' -and $_.path -notlike '*OtherLocal*' }).Count) -eq 2)

# Case 2: already repaired file is idempotent, including non-JSON re-serialisation.
$result2 = RunRepair $case1
$exit2 = [int]$result2[0]
$afterRaw2 = [System.IO.File]::ReadAllText((Join-Path $case1 'content_load.json'))
$data2 = $afterRaw2 | ConvertFrom-Json
Expect 'idempotent-exit-0' ($exit2 -eq 0)
Expect 'idempotent-byte-identical' ($afterRaw2 -ceq $afterRaw1)
Expect 'idempotent-total-5' (@($data2.enabledMods).Count -eq 5)

# Case 3: a missing required local folder is a hard stop with no file mutation.
$case3 = Join-Path $scratch 'case3'
New-Item -ItemType Directory -Path $case3 -Force | Out-Null
MakeFixture $case3 3 0
Remove-Item -LiteralPath (Join-Path $case3 'Mods\.WsiiP1H') -Recurse -Force
$before3 = [System.IO.File]::ReadAllText((Join-Path $case3 'content_load.json'))
$result3 = RunRepair $case3
$out3 = [int]$result3[0]
$after3 = [System.IO.File]::ReadAllText((Join-Path $case3 'content_load.json'))
Expect 'missing-folder-exit-nonzero' ($out3 -ne 0)
Expect 'missing-folder-no-mutation' ($after3 -ceq $before3)

Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
if ($failures -eq 0) { Write-Output 'SELFTEST-PASS local enablement repair'; exit 0 }
Write-Output ('SELFTEST-FAIL ' + $failures + ' check(s)')
exit 1
