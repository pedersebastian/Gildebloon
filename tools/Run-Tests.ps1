<#
.SYNOPSIS
  Runs Gildebloon's in-game tests with a watchdog outside the game, and goes on with the tests that are left after a hang.
.DESCRIPTION
  Uses the DLLs that are in the game's Mods folder now: build CBC and Gildebloon (Debug) first. Only one game can run at a
  time; this waits for one that is open. It ends no other process than the game it started itself.

  The game is taken as hung when its log has been still for a minute and it used no processor time for 45 s, or when the log
  has been still for four minutes whatever it does. (CBC's own watchdog is inside the game, and stops with it.) The log is
  then kept, the game ended and a new one started for the tests that hadn't run; the one it hung in is tried again.
.EXAMPLE
  pwsh -File tools/Run-Tests.ps1                                                  # the whole suite
  pwsh -File tools/Run-Tests.ps1 -Tests GildebloonBrainTest,GildebloonCostTest
  pwsh -File tools/Run-Tests.ps1 -Tests GildebloonScreenTest -Window              # with pictures
  pwsh -File tools/Run-Tests.ps1 -Tests GildebloonLanguageTest -Set @{CBC_LANGUAGES="Dutch,Finnish,French,German"}
.NOTES
  Exit code: 0 all passed, 1 a test failed, 2 the game wasn't there, 3 another game stayed open, 4 no such test, 5 it hung too many times.
#>
[CmdletBinding()]
param(
    # Test classes; none is the whole suite
    [string[]] $Tests = @(),
    [string] $Language = "English",
    # A game with a window, which saves pictures (in the log folder's shots)
    [switch] $Window,
    # Other environment variables for the tests: CBC_LANGUAGES, CBC_RESOLUTIONS, CBC_MAPS, CBC_SOAK, CBC_SUITE...
    [hashtable] $Set = @{},
    # Mods to load besides CBC and Gildebloon, to see that they go together: "FasterForward","UsefulUtilities"
    [string[]] $With = @(),
    [int] $MaxMinutes = 45,
    # How many games may hang before it gives up
    [int] $Hangs = 3,
    [string] $Game = "C:\Program Files\Epic Games\BloonsTD6",
    [string] $LogFolder = (Join-Path ([IO.Path]::GetTempPath()) "Gildebloon-tests")
)

$ErrorActionPreference = "Stop"
$exe = Join-Path $Game "BloonsTD6.exe"
$log = Join-Path $Game "MelonLoader/Latest.log"
if (-not (Test-Path $exe)) { Write-Host "No game at $exe"; exit 2 }
New-Item -ItemType Directory -Force $LogFolder | Out-Null

function Say([string] $text) { Write-Host ("{0:HH:mm:ss} {1}" -f (Get-Date), $text) }

# Read from the file itself: the folder's listing can be behind while the game has it open
function Read-Log {
    try {
        $stream = [IO.File]::Open($log, "Open", "Read", "ReadWrite, Delete")
        try { [IO.StreamReader]::new($stream).ReadToEnd() } finally { $stream.Dispose() }
    }
    catch { "" }
}

function Wait-OtherGame {
    # A game that has ended can stay in the list of processes for as long as something holds on to it
    for ($waited = 0; Get-Process BloonsTD6 -ErrorAction SilentlyContinue | Where-Object { -not $_.HasExited }; $waited += 15) {
        if ($waited -eq 0) { Say "Another game is open: waiting for it" }
        if ($waited -ge 1800) { Say "It is still open after 30 minutes: giving up"; exit 3 }
        Start-Sleep 15
    }
}

# Every test, from the sources next to this script, to know what is left after a hang in a whole suite
$all = Get-ChildItem (Join-Path $PSScriptRoot "../Tests/*.cs") | Select-String "public (?:sealed )?class (Gildebloon\w+Test)\b" |
    ForEach-Object { $_.Matches[0].Groups[1].Value } | Sort-Object -Unique

$env:CBC_LANGUAGE = $Language
$env:CBC_WATCHDOG_SECONDS = "180"
$env:CBC_SCREENSHOTS = if ($Window) { Join-Path $LogFolder "shots" } else { "" }
foreach ($name in $Set.Keys) { Set-Item "env:$name" $Set[$name] }

$left = @($Tests | ForEach-Object { $_ -split "," } | Where-Object { $_ })
$unknown = @($left | Where-Object { $_ -notin $all })
if ($unknown) { Write-Host "No such test: $($unknown -join ', '). There are:`n$($all -join "`n")"; exit 4 }
$failed = @()
$hung = 0
while ($true) {
    Wait-OtherGame
    $env:CBC_TESTS = $left -join ","
    $mods = @("CustomBossChallenge", "CustomBossChallenge.TestBoss", "Gildebloon") + $With
    $arguments = @("moddingDev") + @(if (-not $Window) { "-batchmode" }) + @("--modhelper.offline", "`"--modhelper.only=$($mods -join ';');`"",
        "--modhelper.noaudio", "--modhelper.run", "-q", "test", "mod", "Gildebloon")
    $began = Get-Date
    $process = Start-Process $exe -ArgumentList $arguments -WorkingDirectory $Game -PassThru
    $null = $process.Handle # or its exit code is lost
    $length, $grew, $used, $worked, $why = -1, $began, 0, $began, ""
    while (-not $why -and -not $process.WaitForExit(3000)) {
        $now = Get-Date
        $process.Refresh()
        $size = (Read-Log).Length
        if ($size -ne $length) { $length = $size; $grew = $now }
        $processor = try { $process.TotalProcessorTime.TotalSeconds } catch { $used }
        if ($processor - $used -gt 0.5) { $used = $processor; $worked = $now }
        $still = ($now - $grew).TotalSeconds
        if ($still -gt 60 -and ($now - $worked).TotalSeconds -gt 45) { $why = "hung: its log is still and it does nothing" }
        elseif ($still -gt 240) { $why = "hung: its log has been still for four minutes" }
        elseif (($now - $began).TotalMinutes -gt $MaxMinutes) { $why = "not done after $MaxMinutes minutes" }
    }
    if ($why) { $process.Kill(); $null = $process.WaitForExit(20000) }

    $text = Read-Log
    $kept = Join-Path $LogFolder ("{0:yyyyMMdd-HHmmss}.log" -f $began)
    Set-Content $kept $text
    # A test that was left out counts as succeeded in Mod Helper: only the ones that started ran
    $started = @([regex]::Matches($text, "\] (\w+): starting") | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
    $passed = @($started | Where-Object { $text -match "-$_ succeeded" })
    $broken = @($started | Where-Object { $text -match "-$_ failed" })
    $failed += $broken
    Say ("{0} passed, {1} failed in {2:0.0} min: {3}" -f $passed.Count, $broken.Count, ((Get-Date) - $began).TotalMinutes, $kept)
    foreach ($test in $broken) {
        Say "FAILED $test"
        ($text -split "`n") -match "$test|AssertException" | Select-Object -Last 4 | ForEach-Object { Write-Host "    $($_.Trim())" }
    }
    if (-not $why -and $text -match "Ran \d+ test") { break }

    Say "The game $(if ($why) { $why } else { "ended before its tests did" }), in $($started | Select-Object -Last 1)"
    $planned = if ($left) { $left } else { $all }
    $left = @($planned | Where-Object { $_ -notin $passed -and $_ -notin $broken })
    if (-not $left) { break }
    if (++$hung -ge $Hangs) { Say "Giving up; not run: $($left -join ', ')"; exit 5 }
    Say "Going on with the $($left.Count) that are left"
}
exit [Math]::Min(1, $failed.Count)
