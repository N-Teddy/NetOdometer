# Uses the setup as a person would: installs over a running unzipped copy, updates from within the app, and uninstalls.
# Usage: checks/windows-setup.ps1 <setup> <newer setup> <newer version> [-Name 'NetOdometer Dev'] [-Unzipped <exe of an older copy>] [-Folder <where to install>] [-Served, if the newer one is already at localhost:8000]
param([Parameter(Mandatory)]$Setup, [Parameter(Mandatory)]$Newer, [Parameter(Mandatory)]$Version, $Name = 'NetOdometer', $Unzipped, $Folder = "$env:LOCALAPPDATA\Programs\$Name", [switch]$Served)
$ErrorActionPreference = 'Stop'
$clock = [Diagnostics.Stopwatch]::StartNew()
function Step($What) { "$([int]$clock.Elapsed.TotalSeconds)s  $What" }
# Says on the run's page on GitHub what went wrong, and what the computer looked like then.
trap {
    if ($env:GITHUB_ACTIONS) {
        $seen = @(Get-Process | Where-Object { $_.Name -match 'odometer|python|^is-|bash' } | ForEach-Object { "$($_.Name) $($_.Path) [$($_.MainWindowTitle)]" })
        $seen += "installed: $((Get-ItemProperty $entry -ErrorAction SilentlyContinue).DisplayVersion)"
        $seen += "offered: $(try { (Invoke-RestMethod http://localhost:8000/latest.json -TimeoutSec 5).assets.name } catch { $_ })"
        $seen += "download: $((Get-ChildItem "$Folder\update-files" -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Name) $($_.Length)" }) -join ', ')"
        "::error::$_ | $($seen -join ' | ')"
    }
    break
}
$program = $Name -replace ' ', '.'
$exe = "$Folder\$program.exe"
$id = 'io.github.n-teddy.' + ($Name.ToLower() -replace ' ', '.')
$entry = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\${id}_is1"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$menu = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\$Name.lnk"
$history = "$env:LOCALAPPDATA\$Name\usage.db"
function Assert($Right, $Problem) { if (-not $Right) { throw $Problem } }
function Get-App { @(Get-Process $program -ErrorAction SilentlyContinue) }
# The app marks that it runs with a mutex. This must let go of it, or the next copy thinks it isn't the only one.
function Test-Running {
    $mark = $null
    $found = [Threading.Mutex]::TryOpenExisting("Local\$Name", [ref]$mark)
    if ($found) { $mark.Dispose() }
    $found
}
function Wait-Until([scriptblock]$Ready, $Seconds, $Problem) {
    $end = (Get-Date).AddSeconds($Seconds)
    while (-not (& $Ready)) { Assert ((Get-Date) -lt $end) $Problem; Start-Sleep 1 }
}
function Invoke-Setup($File, $Arguments) {
    $process = Start-Process $File -ArgumentList $Arguments -PassThru
    $null = $process.Handle # or the exit code is lost
    Assert ($process.WaitForExit(180000)) "$File is still running."
    Assert ($process.ExitCode -eq 0) "$File ended with $($process.ExitCode)."
}
Assert (-not (Test-Path $entry)) "$Name is already installed here."
Assert (-not (Get-App)) "$Name is already running."

if ($Unzipped) {
    Step 'An older, unzipped copy is running'
    Start-Process $Unzipped
    Wait-Until { Test-Running } 60 'The older copy did not start.'
    Start-Sleep 5
}

Step 'Install'
Invoke-Setup $Setup '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/LANG=es', "/DIR=`"$Folder`""
Assert (-not (Get-App)) 'The setup should have closed the older copy.'
Assert (-not (Test-Running)) 'Something still says the app is running.'
Assert (Test-Path $exe) 'The app is not there.'
Assert (Test-Path $menu) 'It is not in the Start menu.'
$first = (Get-ItemProperty $entry).DisplayVersion
Step "installed $first"
$old = (New-Object -ComObject WScript.Shell).CreateShortcut($menu).TargetPath
Assert ($old -eq $exe) "The Start menu opens $old."

Step 'Update from within the app'
if (-not $Served) { $server = Start-Process bash -ArgumentList 'checks/serve-update.sh', "`"$($Newer -replace '\\', '/')`"", $Version, 'http://localhost:8000' -PassThru -NoNewWindow }
Start-Sleep 5
$offered = (Invoke-RestMethod http://localhost:8000/latest.json).assets.name
Assert ($offered -eq (Split-Path $Newer -Leaf)) "The pretend release offers $offered."
Start-Process $exe -ArgumentList '--update-feed', 'http://localhost:8000/latest.json', '--update-now'
Wait-Until { (Get-ItemProperty $entry).DisplayVersion -eq $Version } 240 'It was not updated.'
Step 'the new version is in place'
Wait-Until { (Get-App).Count -eq 1 } 30 'The new version should be running, once.'
Start-Sleep 12
Assert ((Get-App).Count -eq 1) 'The new version should still be running, once.'
Assert ((Get-App)[0].Path -eq $exe) 'Another copy is running.'
Assert ((Get-Item $exe).VersionInfo.ProductVersion -like "$Version*") 'The app is not the new version.'
Wait-Until { -not (Test-Path "$Folder\update-files") } 30 'The download was left behind.'
Assert ((Get-Content "$Folder\language.txt") -eq 'es') 'The update forgot the language picked in the setup.'
Step "updated to $((Get-Item $exe).VersionInfo.ProductVersion)"
if ($server) {
    Get-CimInstance Win32_Process -Filter "CommandLine LIKE '%http.server 8000%'" | Where-Object Name -like 'python*' | ForEach-Object { Stop-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }
    Stop-Process -Id $server.Id -ErrorAction SilentlyContinue
}

Step 'Uninstall while it runs'
Set-ItemProperty $run $Name "`"$exe`" --tray"
Invoke-Setup "$Folder\unins000.exe" '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
Wait-Until { -not (Test-Path $Folder) } 20 "Left behind: $((Get-ChildItem $Folder -Recurse -ErrorAction SilentlyContinue).Name -join ', ')"
Assert (-not (Get-App)) 'It is still running.'
Assert (-not (Test-Path $menu)) 'It is still in the Start menu.'
Assert (-not (Test-Path $entry)) 'Windows still lists it.'
Assert ($null -eq (Get-ItemProperty $run).$Name) 'It would still start with Windows.'
Assert (Test-Path $history) 'The history was deleted without asking.'
Step 'PASSED'
