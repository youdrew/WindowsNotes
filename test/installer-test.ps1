# Installer end-to-end test: silent install -> verify files/shortcuts/registry -> run -> silent uninstall -> verify cleanup.
# Safe to run: installs to a temp dir, cleans up after, and relaunches the portable dev instance at the end.
$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
$dir = "D:\Project\WindowNotes"
$setup = Join-Path $dir "WindowNotes-Setup.exe"
$testDir = Join-Path $env:TEMP "wn_installtest"
$startLnk = Join-Path ([Environment]::GetFolderPath("Programs")) "WindowNotes\WindowNotes.lnk"
$startUninstLnk = Join-Path ([Environment]::GetFolderPath("Programs")) "WindowNotes\Uninstall WindowNotes.lnk"
$desktopLnk = Join-Path ([Environment]::GetFolderPath("DesktopDirectory")) "WindowNotes.lnk"
$uninstKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WindowNotes"
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$appData = Join-Path $env:APPDATA "WindowNotes"
$fail = @()
function Check($n, $c, $x) { if ($c) { Write-Output "PASS  $n" } else { $script:fail += $n; Write-Output "FAIL  $n  $x" } }
function Wait-Until([scriptblock]$p, [int]$ms) { $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt $ms){ if(& $p){return $true}; Start-Sleep -Milliseconds 250 }; return $false }

# clean slate
try { Get-Process WindowNotes -ErrorAction Stop | Stop-Process -Force } catch {}
Start-Sleep -Milliseconds 400
if (Test-Path $testDir) { Remove-Item $testDir -Recurse -Force -ErrorAction SilentlyContinue }

Check "setup exe exists" (Test-Path $setup) ""

# --- silent install to temp dir ---
Start-Process -FilePath $setup -ArgumentList "/S", "/DIR=$testDir" -Wait
Start-Sleep -Milliseconds 400
Check "installed WindowNotes.exe" (Test-Path (Join-Path $testDir "WindowNotes.exe")) ""
Check "installed .installed marker" (Test-Path (Join-Path $testDir ".installed")) ""
Check "installed uninstall.exe" (Test-Path (Join-Path $testDir "uninstall.exe")) ""
Check "start menu shortcut created" (Test-Path $startLnk) ""
Check "start menu uninstall shortcut" (Test-Path $startUninstLnk) ""
Check "desktop shortcut created" (Test-Path $desktopLnk) ""
$un = $null; try { $un = Get-ItemProperty -Path $uninstKey -ErrorAction Stop } catch {}
Check "uninstall registry key present" ($null -ne $un) ""
if ($un) {
    Check "  DisplayName set" ($un.DisplayName -like "*WindowNotes*") "got: $($un.DisplayName)"
    Check "  UninstallString points to uninstall.exe" ($un.UninstallString -like "*uninstall.exe*") "got: $($un.UninstallString)"
    Check "  DisplayIcon set" ($un.DisplayIcon -like "*WindowNotes.exe*") ""
}
$runVal = (Get-ItemProperty -Path $runKey -Name WindowNotes -ErrorAction SilentlyContinue).WindowNotes
Check "autostart registry value set" ($runVal -like "*$testDir*") "got: $runVal"

# --- run installed app, confirm it starts and stores data in %AppData% ---
if (Test-Path $appData) { Remove-Item $appData -Recurse -Force -ErrorAction SilentlyContinue }
Start-Process -FilePath (Join-Path $testDir "WindowNotes.exe")
$started = Wait-Until { $null -ne (Get-Process WindowNotes -ErrorAction SilentlyContinue) } 6000
Check "installed app launches" $started ""
$dataOk = Wait-Until { Test-Path (Join-Path $appData "config.json") } 6000
Check "installed app stores data in %AppData%\WindowNotes" $dataOk "expected $appData\config.json"
& (Join-Path $testDir "WindowNotes.exe") --cmd quit
Wait-Until { $null -eq (Get-Process WindowNotes -ErrorAction SilentlyContinue) } 6000 | Out-Null

# --- silent uninstall ---
Start-Process -FilePath (Join-Path $testDir "uninstall.exe") -ArgumentList "/uninstall", "/S" -Wait
$gone = Wait-Until { -not (Test-Path (Join-Path $testDir "WindowNotes.exe")) } 12000
Check "install dir removed after uninstall" $gone ""
Check "start menu shortcut removed" (-not (Test-Path $startLnk)) ""
Check "desktop shortcut removed" (-not (Test-Path $desktopLnk)) ""
$un2 = $null; try { $un2 = Get-ItemProperty -Path $uninstKey -ErrorAction Stop } catch {}
Check "uninstall registry key removed" ($null -eq $un2) ""
$runVal2 = (Get-ItemProperty -Path $runKey -Name WindowNotes -ErrorAction SilentlyContinue).WindowNotes
Check "autostart registry value removed" ($null -eq $runVal2) "got: $runVal2"
# data kept by default (we did not pass /deletedata)
Check "note data preserved on default uninstall" (Test-Path $appData) ""

# cleanup any residue + relaunch portable dev instance
Start-Sleep -Milliseconds 500
if (Test-Path $testDir) { Remove-Item $testDir -Recurse -Force -ErrorAction SilentlyContinue }
Remove-Item $appData -Recurse -Force -ErrorAction SilentlyContinue   # this was created by the temp installed instance
Start-Process -FilePath (Join-Path $dir "WindowNotes.exe") | Out-Null

Write-Output ""
if ($fail.Count -eq 0) { Write-Output "ALL INSTALLER TESTS PASSED" } else { Write-Output ("FAILED: " + ($fail -join "; ")) }
exit $fail.Count
