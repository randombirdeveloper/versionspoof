$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$compiler = 'C:\Program Files\Windhawk\Compiler\bin\clang++.exe'
$source = Join-Path $PSScriptRoot 'NativeControlProbe.cpp'
$output = Join-Path $taskRoot 'dist/native-control-tests'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$nativeOutput = Join-Path $taskRoot 'native/out'
foreach ($architecture in @('64', '32')) {
    $target = if ($architecture -eq '64') { 'x86_64-w64-mingw32' } else { 'i686-w64-mingw32' }
    $probeDirectory = Join-Path $output $architecture
    New-Item -ItemType Directory -Force -Path $probeDirectory | Out-Null
    $probe = Join-Path $probeDirectory 'VersionSpoof.exe'
    & $compiler -target $target -std=c++23 -O2 -Wall -Wextra -Werror -municode -static "-I$taskRoot/native/include" $source -o $probe
    if ($LASTEXITCODE -ne 0) { throw "Native control probe build failed: $architecture" }
    $hook = Join-Path $nativeOutput "VersionSpoofHook$architecture.dll"
    $helper = Join-Path $nativeOutput "VersionSpoofHelper$architecture.exe"
    & $probe $hook $helper
    if ($LASTEXITCODE -ne 0) { throw "Native control probe failed: $architecture, exit $LASTEXITCODE" }
    & $probe $hook $helper --signature-blocked
    if ($LASTEXITCODE -ne 0) { throw "Signature policy probe failed: $architecture, exit $LASTEXITCODE" }
}
