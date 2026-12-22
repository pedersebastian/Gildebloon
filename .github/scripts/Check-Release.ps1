# Checks a release tag before it is released, like Custom Boss Challenge's Check-Release.ps1 does for CBC:
# - the tag is a version like 0.1.0 and matches Version in ModHelperData.cs (Mod Helper shows players that version);
# - CHANGELOG.md describes it, in its own section or in the Unreleased section the release turns into one;
# - TestResults/ingame.json shows a passing full run of the in-game tests on this version and this code.
# "This code" is the hash Custom Boss Challenge's Get-SourceHash.ps1 makes, the same script tools/BossModTests.targets
# uses for the receipt; pass the path of CBC's script as -SourceHashScript. Works in Windows PowerShell 5.1 and
# PowerShell 7.
param(
    [Parameter(Mandatory = $true)] [string] $Tag,
    [Parameter(Mandatory = $true)] [string] $SourceHashScript,
    [string] $Root,
    [string] $Receipt = "TestResults/ingame.json"
)

if (-not $Root) { $Root = Join-Path $PSScriptRoot "../.." }
$ErrorActionPreference = "Stop"
$errors = New-Object System.Collections.Generic.List[string]

function Report([string] $file, [string] $message) {
    $errors.Add("${file}: $message")
    Write-Host "::error file=$file::$message"
}

if ($Tag -notmatch '^\d+\.\d+\.\d+$') {
    Report "ModHelperData.cs" "tag '$Tag' is not a version like 0.1.0"
}

$data = [System.IO.File]::ReadAllText((Join-Path $Root "ModHelperData.cs"))
$match = [regex]::Match($data, 'const string Version = "([^"]+)"')
if (-not $match.Success) {
    Report "ModHelperData.cs" "no Version found"
} elseif ($match.Groups[1].Value -ne $Tag) {
    Report "ModHelperData.cs" "Version is $($match.Groups[1].Value) but the tag is $Tag; Mod Helper would show players the wrong version"
}

$changelog = [System.IO.File]::ReadAllText((Join-Path $Root "CHANGELOG.md"))
$ownSection = $changelog -match "(?m)^## \[$([regex]::Escape($Tag))\]"
$unreleased = [regex]::Match($changelog, '(?ms)^## \[Unreleased\]\s*$(.*?)(?=^## \[|\z)')
$hasUnreleased = $unreleased.Success -and ($unreleased.Groups[1].Value -match '(?m)^\s*-\s+\S')
if (-not $ownSection -and -not $hasUnreleased) {
    Report "CHANGELOG.md" "nothing under Unreleased and no section for $Tag, so the release would have no notes"
}

# The in-game tests can't run on GitHub, so a release needs their receipt
$rerun = "run the full in-game tests on a Debug build and commit $Receipt with the version (see CBC's docs/boss-api.md)"
$receiptPath = Join-Path $Root $Receipt
if (-not (Test-Path $receiptPath)) {
    Report $Receipt "missing: $rerun"
} else {
    $report = [System.IO.File]::ReadAllText($receiptPath) | ConvertFrom-Json
    $failed = @($report.failed)
    if ($failed.Count -gt 0) {
        Report $Receipt "$($failed.Count) in-game test(s) failed: $($failed -join ', ')"
    }
    if ($report.suite -ne "full") {
        Report $Receipt "the in-game tests were a $($report.suite) run, not the full suite; $rerun"
    }
    $skipped = @($report.skipped.PSObject.Properties | ForEach-Object { "$($_.Name) ($($_.Value))" })
    if ($skipped.Count -gt 0) {
        Report $Receipt "$($skipped.Count) in-game test(s) skipped, so this wasn't a full run: $($skipped -join ', ')"
    }
    if ($report.modVersion -ne $Tag) {
        Report $Receipt "the in-game tests ran on version $($report.modVersion), not $Tag; $rerun"
    }
    $sourceHash = & $SourceHashScript -Root $Root
    if ($report.sourceHash -ne $sourceHash) {
        Report $Receipt "the mod's code changed after the in-game tests ran (commit $($report.commit)); $rerun"
    }
}

if ($errors.Count -gt 0) {
    Write-Host "$($errors.Count) release problem(s)"
    exit 1
}
Write-Host "Release $Tag matches ModHelperData.cs, CHANGELOG.md and a passing in-game test run of $Receipt (game $($report.gameVersion))"
