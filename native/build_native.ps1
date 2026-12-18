$ErrorActionPreference = 'Stop'

$RootDir     = Split-Path -Parent $PSScriptRoot
$NativeDir   = $PSScriptRoot
$IncludeDir  = Join-Path $NativeDir 'include'
$SrcDir      = Join-Path $NativeDir 'src'
$OutDir      = Join-Path $NativeDir 'out'
$Obj64Dir    = Join-Path $NativeDir 'obj\x64'
$Obj32Dir    = Join-Path $NativeDir 'obj\x86'
$MinHookDir  = Join-Path $RootDir 'third_party\minhook'
$MinHookInc  = Join-Path $MinHookDir 'include'
$MinHookSrc  = Join-Path $MinHookDir 'src'

$CompilerDir = 'C:\Program Files\Windhawk\Compiler\bin'
$ClangPP     = Join-Path $CompilerDir 'clang++.exe'
$ClangC      = Join-Path $CompilerDir 'clang-20.exe'

New-Item -ItemType Directory -Force -Path $OutDir, $Obj64Dir, $Obj32Dir | Out-Null

function Invoke-Tool {
    param(
        [string]$Exe,
        [string[]]$Arguments
    )
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed with exit code ${LASTEXITCODE}: $Exe $($Arguments -join ' ')"
    }
}

$MinHookSources64 = @(
    (Join-Path $MinHookSrc 'buffer.c'),
    (Join-Path $MinHookSrc 'hook.c'),
    (Join-Path $MinHookSrc 'trampoline.c'),
    (Join-Path $MinHookSrc 'hde\hde64.c')
)

$MinHookSources32 = @(
    (Join-Path $MinHookSrc 'buffer.c'),
    (Join-Path $MinHookSrc 'hook.c'),
    (Join-Path $MinHookSrc 'trampoline.c'),
    (Join-Path $MinHookSrc 'hde\hde32.c')
)

$MinHookObjs64 = @()
foreach ($src in $MinHookSources64) {
    $obj = Join-Path $Obj64Dir ([IO.Path]::GetFileNameWithoutExtension($src) + '.o')
    $MinHookObjs64 += $obj
    Invoke-Tool $ClangC @(
        '-target', 'x86_64-w64-mingw32',
        '-O2', '-w', '-c',
        "-I$MinHookInc",
        $src,
        '-o', $obj
    )
}

$MinHookObjs32 = @()
foreach ($src in $MinHookSources32) {
    $obj = Join-Path $Obj32Dir ([IO.Path]::GetFileNameWithoutExtension($src) + '.o')
    $MinHookObjs32 += $obj
    Invoke-Tool $ClangC @(
        '-target', 'i686-w64-mingw32',
        '-O2', '-w', '-c',
        "-I$MinHookInc",
        $src,
        '-o', $obj
    )
}

$CommonCppFlags = @(
    '-std=c++23',
    '-O2',
    '-Wall',
    '-Wextra',
    '-Werror',
    '-fno-exceptions',
    '-fno-rtti',
    "-I$IncludeDir",
    "-I$MinHookInc"
)

Invoke-Tool $ClangPP (@(
    '-target', 'x86_64-w64-mingw32'
) + $CommonCppFlags + @(
    '-shared',
    '-static',
    (Join-Path $SrcDir 'HookDllMain.cpp')
) + $MinHookObjs64 + @(
    '-o', (Join-Path $OutDir 'VersionSpoofHook64.dll')
))

Invoke-Tool $ClangPP (@(
    '-target', 'i686-w64-mingw32'
) + $CommonCppFlags + @(
    '-shared',
    '-static',
    (Join-Path $SrcDir 'HookDllMain.cpp')
) + $MinHookObjs32 + @(
    '-o', (Join-Path $OutDir 'VersionSpoofHook32.dll')
))

Invoke-Tool $ClangPP (@(
    '-target', 'x86_64-w64-mingw32'
) + $CommonCppFlags + @(
    '-mwindows',
    '-municode',
    '-static',
    (Join-Path $SrcDir 'HelperMain.cpp'),
    '-ladvapi32',
    '-o', (Join-Path $OutDir 'VersionSpoofHelper64.exe')
))

Invoke-Tool $ClangPP (@(
    '-target', 'i686-w64-mingw32'
) + $CommonCppFlags + @(
    '-mwindows',
    '-municode',
    '-static',
    (Join-Path $SrcDir 'HelperMain.cpp'),
    '-ladvapi32',
    '-o', (Join-Path $OutDir 'VersionSpoofHelper32.exe')
))

Invoke-Tool $ClangPP (@(
    '-target', 'x86_64-w64-mingw32',
    '-std=c++23',
    '-O2',
    '-Wall',
    '-Wextra',
    '-Werror',
    "-I$IncludeDir",
    '-shared',
    '-static',
    (Join-Path $SrcDir 'BridgeMain.cpp'),
    '-ladvapi32',
    '-o', (Join-Path $OutDir 'VersionSpoofBridge64.dll')
))

Get-ChildItem $OutDir | Select-Object Name, Length | Format-Table -AutoSize
