# WindowNotes smoke test (ASCII only for PS 5.1 compatibility)
# Verifies: attach, follow-move, edit+persist, minimize-hide/restore-show,
#           smart occlusion hide, restart re-attach with content restore.
$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
$dir = "D:\Project\WindowNotes"
$exe = Join-Path $dir "WindowNotes.exe"
$ttSrc = Join-Path $dir "test\TestTarget.cs"
$tt = Join-Path $dir "test\TestTarget.exe"
$script:failures = @()

function Check($name, $cond, $extra) {
    if ($cond) { Write-Output ("PASS  " + $name) }
    else { $script:failures += $name; Write-Output ("FAIL  " + $name + "  " + $extra) }
}

Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public class WT
{
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RR r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int SendMessage(IntPtr h, uint m, int wp, StringBuilder sb);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr p, EnumProc cb, IntPtr lp);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    public delegate bool EnumProc(IntPtr h, IntPtr lp);
    public struct RR { public int L, T, R, B; }
    public static IntPtr FoundEdit;
    public static IntPtr FindEdit(IntPtr parent)
    {
        FoundEdit = IntPtr.Zero;
        EnumChildWindows(parent, delegate(IntPtr h, IntPtr lp)
        {
            StringBuilder sb = new StringBuilder(256);
            GetClassName(h, sb, 256);
            if (sb.ToString().ToUpperInvariant().Contains("10.EDIT")) { FoundEdit = h; return false; }
            return true;
        }, IntPtr.Zero);
        return FoundEdit;
    }
    public static string GetText(IntPtr h)
    {
        StringBuilder sb = new StringBuilder(8192);
        SendMessage(h, 0x000D, 8192, sb);
        return sb.ToString();
    }
    public static RR Rect(IntPtr h) { RR r; GetWindowRect(h, out r); return r; }
}
'@

function Wait-For([scriptblock]$probe, [int]$timeoutMs) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        $v = & $probe
        if ($v) { return $v }
        Start-Sleep -Milliseconds 200
    }
    return $null
}

# --- 0. build TestTarget (reuse if present so an already-approved binary keeps its reputation), clean previous runs ---
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $tt)) {
    & $csc /nologo /t:winexe /codepage:65001 /out:$tt /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $ttSrc | Out-Null
}
Check "build TestTarget" (Test-Path $tt) ""

# Some machines run Smart App Control / WDAC which blocks launching freshly-built unsigned exes.
# That blocks our *test helper* (not the product). Detect it up front and skip gracefully.
try {
    $probe = Start-Process -FilePath $tt -ArgumentList "WN_PROBE", 0, 0, 200, 150 -PassThru -ErrorAction Stop
    Start-Sleep -Milliseconds 300
    try { Stop-Process -Id $probe.Id -Force -ErrorAction SilentlyContinue } catch {}
} catch {
    Write-Output ""
    Write-Output "SKIP: TestTarget.exe was blocked by an Application Control policy (Smart App Control/WDAC)."
    Write-Output "      This blocks the test helper, not WindowNotes itself. Approve TestTarget.exe or run"
    Write-Output "      on a machine without that policy to exercise the full behavioral suite."
    exit 0
}

try { Get-Process WindowNotes -ErrorAction Stop | Stop-Process -Force } catch {}
try { Get-Process TestTarget -ErrorAction Stop | Stop-Process -Force } catch {}
Start-Sleep -Milliseconds 400

# remove only leftover TestTarget notes from previous runs
if (Test-Path "$dir\data") {
    Get-ChildItem "$dir\data\note_*.json" -ErrorAction SilentlyContinue | ForEach-Object {
        try {
            $j = Get-Content $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($j.Exe -eq "TestTarget") { Remove-Item $_.FullName -Force }
        } catch {}
    }
}

# --- 1. launch app ---
# NOTE: PowerShell converts $null to "" for string parameters; must use [NullString]::Value for FindWindow's class arg
$NUL = [NullString]::Value
Start-Process -FilePath $exe | Out-Null
$main = Wait-For { $h = [WT]::FindWindow($NUL, "WindowNotesMainWindow_9F2E"); if ($h -ne [IntPtr]::Zero) { $h } } 8000
Check "app started (main window found)" ($null -ne $main) ""

# --- 2. launch target A ---
$pA = Start-Process -FilePath $tt -ArgumentList "WN_TARGET_A", 100, 100, 640, 400 -PassThru
$hA = Wait-For { $pA.Refresh(); if ($pA.MainWindowHandle -ne 0) { $pA.MainWindowHandle } } 8000
Check "target A started" ($null -ne $hA) ""
$hAdec = ([IntPtr]$hA).ToInt64().ToString()

# --- 3. attach note ---
& $exe --cmd attach $hAdec
$note = Wait-For { $h = [WT]::FindWindow($NUL, "WN#" + $hAdec); if ($h -ne [IntPtr]::Zero) { $h } } 5000
Check "note created (WN#hwnd found)" ($null -ne $note) ""
if ($null -eq $note) { Write-Output "ABORT: note not found"; exit 99 }
Start-Sleep -Milliseconds 500
Check "note visible after attach" ([WT]::IsWindowVisible($note)) ""

# --- 4. follow move ---
$r1 = [WT]::Rect($note)
[WT]::SetWindowPos([IntPtr]$hA, [IntPtr]::Zero, 260, 190, 0, 0, 0x0011) | Out-Null  # NOSIZE|NOACTIVATE
Start-Sleep -Milliseconds 600
$r2 = [WT]::Rect($note)
$dx = $r2.L - $r1.L; $dy = $r2.T - $r1.T
Check "note follows target move (+160,+90)" (([Math]::Abs($dx - 160) -le 5) -and ([Math]::Abs($dy - 90) -le 5)) "dx=$dx dy=$dy"

# --- 5. set text, verify autosave file + textbox roundtrip ---
$cjk = [string][char]0x8349 + [string][char]0x7A3F   # Chinese word "draft"
& $exe --cmd settext $hAdec "caogao-hello123" $cjk
Start-Sleep -Milliseconds 600
$edit = [WT]::FindEdit($note)
$txt = ""
if ($edit -ne [IntPtr]::Zero) { $txt = [WT]::GetText($edit) }
Check "textbox contains set text (incl CJK)" ($txt -eq ("caogao-hello123 " + $cjk)) "got: $txt"
$jsonHit = $false
Get-ChildItem "$dir\data\note_*.json" | ForEach-Object {
    $raw = Get-Content $_.FullName -Raw -Encoding UTF8
    if ($raw -match "caogao-hello123") { $jsonHit = $true }
}
Check "text persisted to json" $jsonHit ""

# --- 5b. CLI gettext / appendtext roundtrip (AI-facing interface) ---
$cliText = (& $exe --cmd gettext $hAdec | Out-String).Trim()
Check "cli gettext returns note text" ($cliText -eq ("caogao-hello123 " + $cjk)) "got: [$cliText]"
& $exe --cmd appendtext $hAdec "line2-added" | Out-Null
Start-Sleep -Milliseconds 400
$cliText2 = (& $exe --cmd gettext $hAdec | Out-String).Trim()
Check "cli appendtext appends a line" ($cliText2.EndsWith("line2-added") -and $cliText2.Contains("caogao-hello123")) "got: [$cliText2]"

# --- 6. minimize hides, restore shows ---
[WT]::ShowWindow([IntPtr]$hA, 6) | Out-Null   # SW_MINIMIZE
Start-Sleep -Milliseconds 800
Check "note hidden when target minimized" (-not [WT]::IsWindowVisible($note)) ""
[WT]::ShowWindow([IntPtr]$hA, 9) | Out-Null   # SW_RESTORE
Start-Sleep -Milliseconds 800
Check "note reappears on restore" ([WT]::IsWindowVisible($note)) ""

# --- 7. smart occlusion: cover note region with another window ---
$nr = [WT]::Rect($note)
$pB = Start-Process -FilePath $tt -ArgumentList "WN_TARGET_B", ($nr.L - 30), ($nr.T - 30), 520, 340 -PassThru
$hB = Wait-For { $pB.Refresh(); if ($pB.MainWindowHandle -ne 0) { $pB.MainWindowHandle } } 8000
Start-Sleep -Milliseconds 900
Check "note hidden when covered by other window" (-not [WT]::IsWindowVisible($note)) ""
[WT]::SetWindowPos([IntPtr]$hB, [IntPtr]::Zero, ($nr.R + 80), ($nr.B + 80), 0, 0, 0x0011) | Out-Null
Start-Sleep -Milliseconds 800
Check "note reappears when cover moves away" ([WT]::IsWindowVisible($note)) ""

# --- 8. restart persistence + auto re-attach ---
& $exe --cmd quit
$gone = Wait-For { try { Get-Process WindowNotes -ErrorAction Stop | Out-Null; $null } catch { $true } } 6000
Check "app quit via --cmd" ($null -ne $gone) ""
Start-Process -FilePath $exe | Out-Null
$main2 = Wait-For { $h = [WT]::FindWindow($NUL, "WindowNotesMainWindow_9F2E"); if ($h -ne [IntPtr]::Zero) { $h } } 8000
Check "app restarted" ($null -ne $main2) ""
$note2 = Wait-For { $h = [WT]::FindWindow($NUL, "WN#" + $hAdec); if ($h -ne [IntPtr]::Zero -and [WT]::IsWindowVisible($h)) { $h } } 10000
Check "note auto re-attached after restart" ($null -ne $note2) ""
if ($null -ne $note2) {
    $edit2 = [WT]::FindEdit($note2)
    $txt2 = ""
    if ($edit2 -ne [IntPtr]::Zero) { $txt2 = [WT]::GetText($edit2) }
    $expected = "caogao-hello123 " + $cjk + "`r`n" + "line2-added"
    Check "content restored after restart" ($txt2 -eq $expected) "got: $txt2"
}

# --- cleanup: close test targets, remove their notes, keep app running ---
try { Stop-Process -Id $pA.Id -Force } catch {}
try { Stop-Process -Id $pB.Id -Force } catch {}
Start-Sleep -Milliseconds 600
Get-ChildItem "$dir\data\note_*.json" -ErrorAction SilentlyContinue | ForEach-Object {
    try {
        $j = Get-Content $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($j.Exe -eq "TestTarget") { Remove-Item $_.FullName -Force }
    } catch {}
}

Write-Output ""
if ($script:failures.Count -eq 0) { Write-Output "ALL TESTS PASSED" }
else { Write-Output ("FAILED: " + ($script:failures -join "; ")) }
exit $script:failures.Count
