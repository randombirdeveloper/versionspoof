$ErrorActionPreference = 'Stop'
$service = Get-Service -Name VersionSpoof -ErrorAction SilentlyContinue
if ($null -ne $service) {
    Stop-Service -Name VersionSpoof
    & sc.exe delete VersionSpoof
    if ($LASTEXITCODE -ne 0) { throw 'Service removal failed.' }
}
