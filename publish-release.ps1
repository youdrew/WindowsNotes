# Publish a GitHub release for WindowNotes and upload the exe.
# Run this yourself (it uses YOUR stored git credentials at runtime; nothing is saved).
#   powershell -ExecutionPolicy Bypass -File publish-release.ps1
#   powershell -ExecutionPolicy Bypass -File publish-release.ps1 -Tag v1.1.0
param(
    [string]$Tag = "v1.0.0",
    [string]$Repo = "youdrew/WindowsNotes",
    [string]$ExePath = "$PSScriptRoot\WindowNotes.exe",
    [string]$NotesFile = ""
)
$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

if (-not (Test-Path $ExePath)) { Write-Error "exe not found: $ExePath (run build.cmd first)"; exit 1 }

# token from git credential manager, in memory only
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = "git"; $psi.Arguments = "credential fill"
$psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
$p = [System.Diagnostics.Process]::Start($psi)
$p.StandardInput.Write("protocol=https`nhost=github.com`n`n"); $p.StandardInput.Close()
$outText = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
$token = ""
foreach ($line in ($outText -split "`n")) { if ($line.StartsWith("password=")) { $token = $line.Substring(9).Trim() } }
if ($token.Length -eq 0) { Write-Error "no GitHub credential found (push once from this machine first)"; exit 2 }

$headers = @{ Authorization = "token $token"; Accept = "application/vnd.github+json"; "User-Agent" = "WindowNotes-release" }

$notes = "See README for details."
if ($NotesFile -ne "" -and (Test-Path $NotesFile)) { $notes = Get-Content $NotesFile -Raw -Encoding UTF8 }

$body = @{ tag_name = $Tag; target_commitish = "main"; name = "WindowNotes $Tag"; body = $notes } | ConvertTo-Json
$rel = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$Repo/releases" -Headers $headers -Body ([Text.Encoding]::UTF8.GetBytes($body)) -ContentType "application/json"
Write-Output "release created: $($rel.html_url)"

$uploadUrl = ($rel.upload_url -split "\{")[0] + "?name=WindowNotes.exe"
$asset = Invoke-RestMethod -Method Post -Uri $uploadUrl -Headers $headers -InFile $ExePath -ContentType "application/octet-stream"
Write-Output "asset uploaded: $($asset.browser_download_url) ($([Math]::Round($asset.size/1KB)) KB)"
