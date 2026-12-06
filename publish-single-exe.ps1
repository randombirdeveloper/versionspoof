$ErrorActionPreference = 'Stop'

$RootDir = $PSScriptRoot
$Dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $Dotnet)) {
    $Dotnet = (Get-Command dotnet).Source
}

Get-Process -Name VersionSpoof -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

& powershell -ExecutionPolicy Bypass -File (Join-Path $RootDir 'native\build_native.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "Native build failed with exit code $LASTEXITCODE"
}

$DistDir = Join-Path $RootDir 'dist'
if (Test-Path $DistDir) {
    Remove-Item -Path $DistDir -Recurse -Force
}

$ServiceProject = Join-Path $RootDir 'src\VersionSpoof.Service\VersionSpoof.Service.csproj'
$AppProject = Join-Path $RootDir 'src\VersionSpoof.App\VersionSpoof.App.csproj'
$StageRoot = Join-Path $RootDir 'src\VersionSpoof.App\obj\SingleExeStage'
if (Test-Path $StageRoot) {
    Remove-Item -Path $StageRoot -Recurse -Force
}

$ServiceNet10Dir = Join-Path $StageRoot 'service-net10'
$ServiceStandaloneDir = Join-Path $StageRoot 'service-standalone'
$OutNet10Dir = Join-Path $DistDir 'single-exe-net10'
$OutStandaloneDir = Join-Path $DistDir 'single-exe-standalone'

& $Dotnet publish $ServiceProject -c Release -r win-x64 --self-contained false -p:SingleFileBundle=true -o $ServiceNet10Dir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "Service net10 single-file publish failed with exit code $LASTEXITCODE"
}

& $Dotnet publish $ServiceProject -c Release -r win-x64 --self-contained true -p:SingleFileBundle=true -o $ServiceStandaloneDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "Service standalone single-file publish failed with exit code $LASTEXITCODE"
}

$ServiceNet10Exe = Join-Path $ServiceNet10Dir 'VersionSpoof.Service.exe'
$ServiceStandaloneExe = Join-Path $ServiceStandaloneDir 'VersionSpoof.Service.exe'

& $Dotnet publish $AppProject -c Release -r win-x64 --self-contained false -p:SingleFileBundle=true "-p:ServiceSingleFilePath=$ServiceNet10Exe" -o $OutNet10Dir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "App net10 single-file publish failed with exit code $LASTEXITCODE"
}

& $Dotnet publish $AppProject -c Release -r win-x64 --self-contained true -p:SingleFileBundle=true "-p:ServiceSingleFilePath=$ServiceStandaloneExe" -o $OutStandaloneDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "App standalone single-file publish failed with exit code $LASTEXITCODE"
}

foreach ($dir in @($OutNet10Dir, $OutStandaloneDir)) {
    Get-ChildItem -Path $dir | Where-Object { $_.Name -ne 'VersionSpoof.exe' } | Remove-Item -Recurse -Force
    $items = @(Get-ChildItem -Path $dir)
    if ($items.Count -ne 1 -or $items[0].Name -ne 'VersionSpoof.exe') {
        throw "Expected single VersionSpoof.exe in $dir"
    }
}

Get-ChildItem -Path $OutNet10Dir, $OutStandaloneDir -File | Select-Object FullName, @{Name='SizeMB';Expression={[Math]::Round($_.Length / 1MB, 2)}} | Format-Table -AutoSize
