<h1 align="center">
<img align="left" alt="Icon" height="90" src="Icon.png">
Gildebloon
</h1>

A boss for [Custom Boss Challenge](https://github.com/pedersebastian/CustomBossChallenge): a golden vault that takes your
cash, hides behind a shield made of it and pays it back when it is beaten. It needs Custom Boss Challenge, and shows up in
its Boss Creator once both are installed. Not released yet.

[![Requires BTD6 Mod Helper](https://raw.githubusercontent.com/gurrenm3/BTD-Mod-Helper/master/banner.png)](https://github.com/gurrenm3/BTD-Mod-Helper#readme)

## Building and testing

Keep this folder next to `CustomBossChallenge` in Mod Sources.

```
dotnet build -c Debug
dotnet test --project UnitTests
```

The build uses the `CustomBossChallenge.dll` in the game's `Mods` folder (`-p:CbcDll=<path>` for another one). The in-game
tests run with CBC's script, from CBC's folder:

```
pwsh -File .github/scripts/Run-InGameTests.ps1 -Language English -Suite full -Mod Gildebloon
```

`UnityProject/Assets/Editor/BuildGildebloon.cs` (the layout, textures and portraits) needs CBC's Unity project: copy it
to `UnityProject/Assets/Editor` there, run it as CBC's CONTRIBUTING.md runs `BuildTierLook`, but with
`-executeMethod BuildGildebloon.Build` and without `-nographics`, and move the new files from CBC's `Bundles/` and
`Images/` here.

How the boss works is in [docs/gildebloon.md](docs/gildebloon.md), and the boss API in CBC's `docs/boss-api.md`.
