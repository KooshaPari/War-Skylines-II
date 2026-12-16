# One-shot [desk-win] build, test, reflection verification, and deploy gate for WsiiCivis.
# Exits non-zero on the first failure. Never launches the game directly; use tools\cs2ctl.py for Steam launch.
param(
    [switch]$Deploy,
    [switch]$BuildUI,
    [switch]$EnableTestBridge,
    [string]$GameManaged = 'C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed',
    [string]$ModsRoot = (Join-Path $env:USERPROFILE 'AppData\LocalLow\Colossal Order\Cities Skylines II\Mods')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$coreProj = Join-Path $root 'src\Wsii.Civis.Core\Wsii.Civis.Core.csproj'
$modProj = Join-Path $root 'src\Wsii.Civis.Mod\Wsii.Civis.Mod.csproj'
$testProj = Join-Path $root 'tests\Wsii.Civis.Core.Tests\Wsii.Civis.Core.Tests.csproj'
$uiRoot = Join-Path $root 'src\Wsii.Civis.UI'
$releaseOut = Join-Path $root 'artifacts\Civis\Release'
$builtDll = Join-Path $releaseOut 'WsiiCivis.dll'
$coreDll = Join-Path $releaseOut 'Wsii.Civis.Core.dll'
$modJson = Join-Path $releaseOut 'mod.json'

function Step([string]$name, [scriptblock]$body) {
    Write-Output ('== ' + $name)
    & $body
    if ($LASTEXITCODE -ne 0) {
        Write-Output ('CIVIS-DESK-FAIL ' + $name + ' exit=' + $LASTEXITCODE)
        exit 1
    }
}

Step 'build-core-net48' { & dotnet build $coreProj -c Release -p:CivisCoreTfm=net48 -v q --nologo }
Step 'core-tests' { & dotnet run --project $testProj -c Release -p:RestoreIgnoreFailedSources=true --nologo }
Step 'ui-coherent-lint' { & node (Join-Path $uiRoot 'scripts\check-coherent-ui.mjs') }
Step 'ui-coherent-tests' { & node --test (Join-Path $uiRoot 'tests\coherent-ui.test.mjs') }

if ($BuildUI) {
    Push-Location $uiRoot
    try {
        Step 'ui-npm-ci' { & npm ci --no-audit --no-fund }
        Step 'ui-webpack-build' { & npm run build }
    }
    finally {
        Pop-Location
    }
}

Step 'build-mod-release-ilpp' { & dotnet build $modProj -c Release -p:GameManaged=$GameManaged --nologo }

Write-Output '== verify-civis-assembly'
if (-not (Test-Path $builtDll)) { throw "Missing built mod assembly: $builtDll" }
if (-not (Test-Path (Join-Path $GameManaged 'Game.dll'))) { throw "Missing Game.dll under $GameManaged" }

$resolver = {
    param($s, $e)
    $name = (New-Object System.Reflection.AssemblyName($e.Name)).Name
    foreach ($candidate in @((Join-Path $releaseOut ($name + '.dll')), (Join-Path $GameManaged ($name + '.dll')))) {
        if (Test-Path $candidate) { return [System.Reflection.Assembly]::ReflectionOnlyLoadFrom($candidate) }
    }
    return $null
}
[System.AppDomain]::CurrentDomain.add_ReflectionOnlyAssemblyResolve($resolver)

$modAsm = [System.Reflection.Assembly]::ReflectionOnlyLoadFrom((Resolve-Path $builtDll))
$gameAsm = [System.Reflection.Assembly]::ReflectionOnlyLoadFrom((Join-Path $GameManaged 'Game.dll'))
$tf = $modAsm.GetCustomAttributesData() | Where-Object { $_.AttributeType.FullName -eq 'System.Runtime.Versioning.TargetFrameworkAttribute' } | Select-Object -First 1
$tfVal = if ($tf -and $tf.ConstructorArguments.Count -gt 0) { [string]$tf.ConstructorArguments[0].Value } else { '' }
if ($tfVal -notlike '.NETFramework,Version=v4.8*') { throw "Unexpected TargetFramework: $tfVal" }

$modType = $modAsm.GetType('Wsii.Civis.Mod.Mod', $false)
if (-not $modType) { throw 'Missing entry type Wsii.Civis.Mod.Mod' }
$imodType = $gameAsm.GetType('Game.Modding.IMod', $false)
if (-not $imodType -or (@($modType.GetInterfaces() | Where-Object { $_.FullName -eq 'Game.Modding.IMod' }).Count -ne 1)) {
    throw 'Wsii.Civis.Mod.Mod does not implement Game.Modding.IMod'
}
$simType = $modAsm.GetType('Wsii.Civis.Mod.Systems.CivisSimulationSystem', $false)
if (-not $simType) { throw 'Missing CivisSimulationSystem' }
Write-Output ("ok   assembly verified tf=$tfVal entry=$($modType.FullName)")

if ($Deploy) {
    Write-Output '== deploy-civis'
    if (-not (Test-Path $ModsRoot)) { throw "Mods folder not found: $ModsRoot" }
    $dest = Join-Path $ModsRoot 'WsiiCivis'
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Copy-Item $builtDll $dest -Force
    if (Test-Path $coreDll) { Copy-Item $coreDll $dest -Force }
    if (Test-Path $modJson) { Copy-Item $modJson $dest -Force }
    $pdb = Join-Path $releaseOut 'WsiiCivis.pdb'
    if (Test-Path $pdb) { Copy-Item $pdb $dest -Force }

    $flagPath = Join-Path $dest 'civis_test_bridge.flag'
    if ($EnableTestBridge) {
        Set-Content -Path $flagPath -Value '1' -Encoding ASCII
        Write-Output ("enabled test bridge flag: $flagPath")
    }

    Write-Output ("deployed $dest")
    Write-Output 'Next (live Steam launch + BDD + soak):'
    Write-Output '  py tools\cs2ctl.py launch'
    Write-Output '  py tools\cs2ctl.py await-mod --timeout 180'
    Write-Output '  py tools\cs2ctl.py play'
    Write-Output '  py tools\civis_bdd_runner.py run-slice4'
    Write-Output '  py tools\civis_soak.py --live-bridge --samples 10 --interval 1.0'
}

Write-Output 'CIVIS-DESK-GATE-PASS'
exit 0
