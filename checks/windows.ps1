# Updates an unpacked copy of the app to a newer version. Usage: checks/windows.ps1 <zip> <newer zip> <newer version>
param([Parameter(Mandatory)]$Zip, [Parameter(Mandatory)]$Newer, [Parameter(Mandatory)]$Version)
$ErrorActionPreference = 'Stop'
$folder = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid())
Expand-Archive $Zip $folder
$exe = "$folder\NetOdometer\NetOdometer.exe"
"before: $((Get-Item $exe).VersionInfo.ProductVersion)"
$server = Start-Process bash -ArgumentList 'checks/serve-update.sh', ($Newer -replace '\\', '/'), $Version, 'http://localhost:8000' -PassThru -NoNewWindow
Start-Sleep 5
$old = Start-Process $exe -ArgumentList '--update-feed', 'http://localhost:8000/latest.json', '--update-now' -PassThru
if (-not $old.WaitForExit(120000)) { throw 'The old version is still running.' }
Start-Sleep 10
$new = @(Get-Process NetOdometer -ErrorAction SilentlyContinue)
"after: $((Get-Item $exe).VersionInfo.ProductVersion), running: $($new.Count)"
if ((Get-Item $exe).VersionInfo.ProductVersion -notlike "$Version*") { throw 'It was not updated.' }
if ($new.Count -ne 1) { throw 'The new version should be running, once.' }
$left = @(Get-ChildItem $folder -Recurse | Where-Object { $_.Name -like '*.netodometer-old' -or $_.Name -eq 'update-files' })
if ($left.Count) { throw "Left behind: $($left.Name -join ', ')" }
$new | Stop-Process
$server | Stop-Process
# Bash has started Python as a program of its own, which would keep the port.
Get-CimInstance Win32_Process -Filter "CommandLine LIKE '%http.server 8000%'" | Where-Object Name -like 'python*' | ForEach-Object { Stop-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }
'PASSED'
