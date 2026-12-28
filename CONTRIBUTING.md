# Working on Gildebloon

How to build and test the mod. What the boss does is in the [README](README.md), how it is made and why in
[docs/gildebloon.md](docs/gildebloon.md), and what was tried on the way in [docs/history.md](docs/history.md).

## Building

Keep this folder next to `CustomBossChallenge` in Mod Sources, where Mod Helper puts `btd6.targets`.

```
dotnet build -c Debug
dotnet test --project UnitTests
```

A build uses the `CustomBossChallenge.dll` in the game's `Mods` folder (`-p:CbcDll=<path>` for another one) and copies the
mod there. Build Custom Boss Challenge (CBC) first: against an old one the errors are about things that don't exist.
`-t:Compile` only compiles, and leaves `Mods` alone.

When `MinCbcVersion` names a CBC that isn't released yet, build CBC's `master` in Debug and start the game with the environment
variable `CBC_PRETEND_VERSION` set to that version. GitHub's build fails until the release is out.

The mod's own code uses nothing of CBC but its boss API (CBC's `docs/boss-api.md`), in the version `MinCbcVersion` names.
The in-game tests use only that and `CustomBossChallenge.Api.Testing`, so the check passes for a Debug build too. The names of
CBC's objects on the screen (`CustomBossPanel` and the like) are the one thing they know beside it. Check a Release build:

```
dotnet build -c Release
pwsh -File tools/check-cbc-surface.ps1 -Dll <path to the built Gildebloon.dll>
```

## Testing in the game

The in-game tests are in `Tests/` and in Debug builds only. They play real matches in a game without a window, and need
the game closed:

```
pwsh -File tools/Run-Tests.ps1
pwsh -File tools/Run-Tests.ps1 -Tests GildebloonBrainTest,GildebloonScreenTest
```

The script watches the game from outside, ends it when it hangs and goes on with the tests that are left. The whole suite
takes about 20 minutes. `-Window` plays in a window and saves pictures.

A release needs the receipt of a full run, `TestResults/ingame.json`, which CBC's script writes. Run it from CBC's folder:

```
pwsh -File .github/scripts/Run-InGameTests.ps1 -Language English -Suite full -Mod Gildebloon
```

Every run changes the receipt, so put it back afterwards when it isn't for a release: `git checkout TestResults/ingame.json`.

Some tests look at a sample, and take more when asked. Give the variables with `-Set @{NAME="value"}`:

| Variable | Test | What |
|---|---|---|
| `CBC_LANGUAGES` | `GildebloonLanguageTest` | `Dutch,Finnish` or `All`; without it the languages that are hardest to fit. A few at a time, so a crash doesn't cost the whole run |
| `CBC_RESOLUTIONS` | `GildebloonScreenTest` | `1024x768,1280x800`; without it 16:9, 16:10, 4:3, 21:9 and 32:9 |
| `CBC_MAPS` | `GildebloonMapsTest` | `Quad,Ravine`, or `2/6` for the second sixth of all the game's maps |
| `CBC_SOAK` | `GildebloonSoakTest` | how many matches, left halfway |
| `CBC_SUITE` | all | `quick` leaves out the tests marked `[FullSuiteOnly]` |

`GildebloonCostTest` and `GildebloonProjectileCostTest` measure time: run them with nothing else going on.

## Texts

The texts are in `Boss/GildebloonTexts.cs` and, for each language, in `Localization/`. `LocalizationTests` fails when a
language lacks one, and `GildebloonLanguageTest` when one doesn't fit or its font lacks a letter.

## Models and pictures

The body, the padlock, the pile of money and the glow are made in Blender by the scripts in `tools/blender/`, and written to
`Bundles/` by their `build-*.py`. The portraits come from `build-portraits.py`. Gold Rush's rounds are made by
`tools/make-gildebloon-rounds.py`.

The simpler look that shows when the body can't be loaded is made in Unity by
`UnityProject/Assets/Editor/BuildGildebloon.cs`. It needs CBC's Unity project: copy it to `UnityProject/Assets/Editor` there,
run it as CBC's CONTRIBUTING.md runs `BuildTierLook`, but with `-executeMethod BuildGildebloon.Build` and without
`-nographics`, and move the new files from CBC's `Bundles/` and `Images/` here.

## Changes

Write each change under `Unreleased` in [CHANGELOG.md](CHANGELOG.md), as the player sees it.
