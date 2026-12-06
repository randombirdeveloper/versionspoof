$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Administrator required.'
}
if (Get-Service -Name VersionSpoof -ErrorAction SilentlyContinue) {
    throw 'VersionSpoof service already exists. Stop and uninstall the service before updating.'
}
$taskRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft/dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
$installation = Join-Path $env:ProgramFiles 'VersionSpoof'
$serviceDirectory = Join-Path $installation 'Service'
$appDirectory = Join-Path $installation 'App'
if (Test-Path -LiteralPath $installation) { throw 'Installation directory already exists. Review or relocate it before installing.' }
New-Item -ItemType Directory -Path $installation | Out-Null
$security = [Security.AccessControl.DirectorySecurity]::new()
$security.SetAccessRuleProtection($true, $false)
foreach ($entry in @(@('S-1-5-18', 'FullControl'), @('S-1-5-32-544', 'FullControl'), @('S-1-5-32-545', 'ReadAndExecute'))) {
    $sid = [Security.Principal.SecurityIdentifier]::new($entry[0])
    $rule = [Security.AccessControl.FileSystemAccessRule]::new($sid, $entry[1], 'ContainerInherit,ObjectInherit', 'None', 'Allow')
    $security.AddAccessRule($rule)
}
Set-Acl -LiteralPath $installation -AclObject $security
New-Item -ItemType Directory -Path $serviceDirectory, $appDirectory | Out-Null
& $dotnet publish (Join-Path $taskRoot 'src/VersionSpoof.Service/VersionSpoof.Service.csproj') -c Release -r win-x64 --self-contained true -o $serviceDirectory
if ($LASTEXITCODE -ne 0) { throw 'Service publish failed.' }
& $dotnet publish (Join-Path $taskRoot 'src/VersionSpoof.App/VersionSpoof.App.csproj') -c Release -r win-x64 --self-contained true -o $appDirectory
if ($LASTEXITCODE -ne 0) { throw 'Application publish failed.' }
$servicePath = Join-Path $serviceDirectory 'VersionSpoof.Service.exe'
New-Service -Name VersionSpoof -BinaryPathName ('"' + $servicePath + '"') -StartupType Manual -DisplayName VersionSpoof
Start-Service -Name VersionSpoof
Write-Output (Join-Path $appDirectory 'VersionSpoof.exe')
