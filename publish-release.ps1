# Publish a GitHub release for WindowNotes and upload the installer + portable exe.
# Run this yourself (it uses YOUR stored git credentials at runtime; nothing is saved).
#   powershell -ExecutionPolicy Bypass -File publish-release.ps1
#   powershell -ExecutionPolicy Bypass -File publish-release.ps1 -Tag v1.1.0 -NotesFile release-notes-v1.0.0.md
param(
    [string]$Tag = "v1.0.0",
    [string]$Repo = "youdrew/WindowsNotes",
    [string]$NotesFile = "$PSScriptRoot\release-notes-v1.0.0.md"
)
$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

# Build fresh artifacts so the release always matches source
Write-Output "building artifacts..."
cmd /c "$PSScriptRoot\build.cmd" | Out-Null
cmd /c "$PSScriptRoot\build-setup.cmd" | Out-Null
$assets = @(
    (Join-Path $PSScriptRoot "WindowNotes-Setup.exe"),
    (Join-Path $PSScriptRoot "WindowNotes.exe")
)
foreach ($a in $assets) { if (-not (Test-Path $a)) { Write-Error "missing artifact: $a"; exit 1 } }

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
if ($NotesFile -ne "" -and (Test-Path $NotesFile)) {
    # [string] cast strips the PSObject note-properties Get-Content attaches,
    # otherwise ConvertTo-Json serializes them and GitHub rejects body as an object (422).
    $raw = Get-Content -LiteralPath $NotesFile -Raw -Encoding UTF8
    if ($raw) { $notes = [string]$raw }
}

# reuse an existing release for this tag if present, else create it
$rel = $null
try { $rel = Invoke-RestMethod -Method Get -Uri "https://api.github.com/repos/$Repo/releases/tags/$Tag" -Headers $headers } catch {}
if ($null -eq $rel) {
    $body = @{ tag_name = $Tag; target_commitish = "main"; name = "WindowNotes $Tag"; body = $notes } | ConvertTo-Json
    $rel = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$Repo/releases" -Headers $headers -Body ([Text.Encoding]::UTF8.GetBytes($body)) -ContentType "application/json"
    Write-Output "release created: $($rel.html_url)"
} else {
    Write-Output "release exists, uploading assets: $($rel.html_url)"
}

foreach ($a in $assets) {
    $name = [IO.Path]::GetFileName($a)
    # delete an existing asset of the same name so re-runs don't 422
    foreach ($ex in $rel.assets) { if ($ex.name -eq $name) { try { Invoke-RestMethod -Method Delete -Uri $ex.url -Headers $headers | Out-Null } catch {} } }
    $uploadUrl = ($rel.upload_url -split "\{")[0] + "?name=$name"
    $asset = Invoke-RestMethod -Method Post -Uri $uploadUrl -Headers $headers -InFile $a -ContentType "application/octet-stream"
    Write-Output "uploaded: $($asset.browser_download_url) ($([Math]::Round($asset.size/1KB)) KB)"
}
Write-Output "done."
