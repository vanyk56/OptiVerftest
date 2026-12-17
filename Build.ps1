param([string]$Destination = "$PSScriptRoot\artifacts\win-x64")
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-DotnetChecked {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $args" }
}
Invoke-DotnetChecked restore -r win-x64 --locked-mode
Invoke-DotnetChecked build -c Release --no-restore
Invoke-DotnetChecked run --project Tests -c Release --no-build
Invoke-DotnetChecked run --project Preview -c Release --no-build -- "$PSScriptRoot\artifacts\shots"
foreach ($project in 'Cli','Broker','SensorsHost','Studio') {
    Invoke-DotnetChecked publish $project -c Release -r win-x64 --no-restore --self-contained true -o $Destination
}
Copy-Item -Recurse -Force Notices,Examples,Docs -Destination $Destination
Copy-Item -Force README_RU.md,Sandbox.cmd -Destination $Destination
