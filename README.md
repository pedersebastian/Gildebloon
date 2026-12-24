<h1 align="center">
<img align="left" alt="Icon" height="90" src="Icon.png">
Gildebloon
</h1>

A boss for Bloons TD 6, made for the mod
[Custom Boss Challenge](https://github.com/pedersebastian/CustomBossChallenge): a golden vault that takes your cash, hides
behind a shield made of it and pays it back when it is beaten. It needs Custom Boss Challenge, and shows up in its Boss
Creator once both are [installed](#installation).

<p align="center">
<img alt="Gildebloon" height="220" src="Images/Gildebloon.png">
<img alt="Elite Gildebloon" height="220" src="Images/GildebloonElite.png">
</p>

[![Requires BTD6 Mod Helper](https://raw.githubusercontent.com/gurrenm3/BTD-Mod-Helper/master/banner.png)](https://github.com/gurrenm3/BTD-Mod-Helper#readme)

## Installation

1. Install [MelonLoader](https://melonwiki.xyz/) (0.7.3 or newer) and
   [BTD6 Mod Helper](https://github.com/gurrenm3/BTD-Mod-Helper#readme) (3.6.9 or newer).
2. Install [Custom Boss Challenge](https://github.com/pedersebastian/CustomBossChallenge#installation), 2.18.0 or newer.
   With an older one, Gildebloon is left out.
3. Download `Gildebloon.dll` from the [latest release](https://github.com/pedersebastian/Gildebloon/releases/latest) and
   put it in the `Mods` folder of your BTD6 installation.
4. Start the game, open the **Boss Creator** from the main menu and choose Gildebloon as the boss.

## How the boss fights

Gildebloon is after your cash more than your lives. What it takes goes into its **Vault**, and you get it back with a
bonus if you beat it. The numbers below are its own, before any changes you make to the boss in Custom Boss Challenge.

### All the time

- **Toll:** every 6 seconds it takes 2% of your cash (Elite: 4%). There is no upper limit, so sitting on a pile of money
  costs you. Stolen cash does not count as spent in Least Cash.
- **Skittish:** if it loses 10% of its full health within one second, it dashes ahead along the track. It can do this at
  most once every 3 seconds. Near the exit the dash is shorter or doesn't come, so it never dashes out.
- **Tarnish:** hits from the Alchemist do 50% more damage to it. Damage over time gets no bonus, and that is what the
  Glue Gunner does to it.
- **Guarding its gold:** upgrades that can make money (for example Supply Drop, Merchantman or Rubber to Gold) do only
  half damage to it, and so do towers in range of a Monkey Town.
- **Interest (Elite only, not in CHIMPS):** when nothing has hit it for 2 seconds, the cash in its Vault grows by 1%
  each second. This gives it no shield, and is part of what you get back.

### At each skull: Repossession!

![Repossession: the gold shield, a locked Banana Farm and the ring that shows its reach](docs/repossession.jpg)

Normal Gildebloon has 4 skulls (at 80, 60, 40 and 20% health), Elite has 7 (one for every 12.5% lost). No single hit
takes it past a skull. At each one:

- It can't be damaged for 3 seconds.
- It takes 10% of your cash (Elite: 15%) and turns it into a **gold shield**, at most 10% of its full health (Elite:
  15%). The shield lasts 8 seconds (Elite: 10) after it can be damaged again, unless you break it first. While the
  shield is up, Gildebloon moves at half speed.
- Towers near it stop attacking for 3 seconds. Banana Farms near it are locked for 12 seconds: they stop working and
  can't be sold. The reach grows with the tier.
- It sends **Tax Collectors**, golden MOAB-class bloons. One that leaks costs no lives, but takes a share of your cash:
  MOAB 5%, BFB 8%, ZOMG 10%, fortified ZOMG 12%. While Gildebloon is alive, that cash goes into the Vault.

![Elite Gildebloon sending a Tax Collector at a skull](docs/tax-collector.jpg)

### Beating it

Beat it and it pays back what is in its Vault and a fifth more (in CHIMPS: only what it took). If it leaks, it keeps what it
took.

![Victory over Gildebloon](docs/victory.jpg)

### Tier by tier

| Tier | Health | Elite health | Tax Collectors per skull | Elite Tax Collectors per skull | Reach at a skull |
|---|---|---|---|---|---|
| 1 | 12,000 | 30,000 | 2 MOABs | 2 BFBs | 50 |
| 2 | 45,000 | 180,000 | 2 MOABs | 2 BFBs | 55 |
| 3 | 200,000 | 1,150,000 | 3 BFBs | 3 ZOMGs | 60 |
| 4 | 450,000 | 4,700,000 | 3 BFBs | 3 fortified ZOMGs | 65 |
| 5 | 1,900,000 | 22,000,000 | 4 ZOMGs | 4 fortified ZOMGs | 70 |

It also gets a little faster with each tier. Elite moves as fast as normal.

### Gold Rush rounds

With **Boss Event Rounds** on, you play Gildebloon's own rounds, Gold Rush, up to round 140. They are about as strong as
the normal rounds, but with more metal bloons from round 11, tighter groups of MOAB-class bloons from round 40, and a
short, dense rush on the round before each boss (39, 59, 79, 99 and 119). In CHIMPS you get the CHIMPS events' rounds
instead, unless you choose the boss's own.

The design, the reasons behind the numbers and how it all is built are in [docs/gildebloon.md](docs/gildebloon.md).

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

`GildebloonLanguageTest` checks the texts in the languages that are hardest to fit. Set `CBC_LANGUAGES` for others, a few at
a time so that a crash doesn't cost the whole run: `$env:CBC_LANGUAGES = "Dutch,English,Finnish,French"`, or `All`.

`UnityProject/Assets/Editor/BuildGildebloon.cs` (the layout and textures; the portraits come from
`tools/blender/build-portraits.py`) needs CBC's Unity project: copy it to `UnityProject/Assets/Editor` there, run it as CBC's CONTRIBUTING.md runs `BuildTierLook`, but with
`-executeMethod BuildGildebloon.Build` and without `-nographics`, and move the new files from CBC's `Bundles/` and
`Images/` here.

The boss API is described in CBC's `docs/boss-api.md`. The mod's own code uses nothing else of CBC; check a Release
build (it has no tests, which use more) with:

```
dotnet build -c Release
pwsh -File tools/check-cbc-surface.ps1 -Dll <path to the built Gildebloon.dll>
```

## AI disclaimer

This mod was made with the help of AI. Most of the code, tests, documentation and translations were written by
Claude (Anthropic) through Claude Code, guided, reviewed and play-tested by me. The translations are machine-made and
may sound unnatural in some languages; corrections are welcome as an issue or a pull request in this repository.

## License

[MIT](LICENSE). This is a fan-made mod, not made or endorsed by Ninja Kiwi. Bloons TD 6 and its art, also where it shows
in the screenshots here, belong to Ninja Kiwi.
