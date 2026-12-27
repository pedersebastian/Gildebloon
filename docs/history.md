# What was tried and measured

Notes from making Gildebloon, kept because they say why it is the way it is. How it works now is in
[gildebloon.md](gildebloon.md). It was part of Custom Boss Challenge (CBC) until December 2026, so issue numbers from then
(#25, #235, #291, #363 to #388) are CBC's; the others are this repository's.

## Spike findings (BTD6 57.4, 2026-11-18)

Measured with a throwaway in-game test.

- **Own boss type works.** Adding a cloned boss model `Gildebloon1` to the match's GameModel (in `OnNewGameModel`)
  and setting `Simulation.model.bossBloonType = "Gildebloon"` right before `BossBloonManager.SpawnBoss(1, false)`
  spawns `Gildebloon1` with the model's health. No errors were logged and the game's boss panel shows. The game sets
  `bossBloonType` from `InGameData.bossData.bossBloon` *after* `OnNewGameModel`, so the type must be set right before
  each spawn (as `Patches.MixedBosses` does), not in `OnNewGameModel`. `bossData.bossBloon` stays a game boss
  (Bloonarius), which keeps the game's boss panel and leaderboard code on known data.
- **Victory, defeated tiers and ranked time** work for the cloned boss as for a game boss (`gameWon`, tier 1
  defeated, `GetBossTotalCompletionTime` counted).
- **Cash.** In single player the only cash manager has index **-1**, not 0 (`Simulation.GetCash(0)` throws "No Cash
  Manager for Index: 0"). `Simulation.RemoveCash(amount, CashType.Normal, -1, CashSource.Normal)` and
  `AddCash(amount, CashType.Normal, -1, CashSource.Normal, null, false)` work. Neither changes `cashSpent`, so stealing
  doesn't count against Least Cash.
- **Shield at runtime.** `Bloon.AddArmourLayer(new BloonArmour {id, amount, original})` gives a live boss armour
  (`HasArmour`, `CurrentArmourAmount`, `CurrentArmourProportion`). This is the Vault.

## A boss type of its own

The game's `BossType` enum can't get a value. CBC gives it a number the game doesn't use for the run and
writes it by name in files and codes. The game itself only ever sees the string `bossBloonType` and model ids
`Gildebloon1`..`Gildebloon5`, `GildebloonElite1`..`GildebloonElite5`.

## Checked once by hand (2026-11-18)

A throwaway in-game probe, not kept as a test, checked what the tests don't: Elite's Interest (the Vault grew 303 ->
315 in 4 s without a theft), the CHIMPS payout (x1), Skittish (one 12 % hit: one dash of 60), Tarnish (an Alchemist's
100-damage potion did 150, a dart 100; on 2026-12-24 it did 100, see #61), a leaking Tax Collector (takes 5 % of the cash and no lives, also with 50
lives) and Retry Last Round after Gildebloon leaked (offered, and Gildebloon comes back with its Vault and shield).

It found that a leaking Gildebloon counted as beaten (and paid out, so no retry was offered): the game takes a boss
away through `BossBloonManager.BloonDestroyed` also when it leaks, so a Gildebloon with health left isn't counted
there now. A leaking Tax Collector cost the lives of the bloons inside it whatever its model's leak damage said, so
the boss API's `Patches.Bloon_Leaked` (#370) holds the lives up while it leaks and puts them back, when
`GildebloonBoss.OnOwnedBloonLeaked` says it dealt with the leak.

## Numbers that were changed

- **The Toll had a cap** until 2026-11-21: $150 a theft at tier 1, which was 0.15 % of $100,000. Now it is a share with no
  cap.
- **Every Toll gave a shield** until 2026-11-22. A farming player's towers couldn't break it as fast as it was rebuilt: with
  $847,000 at tier 2 every Toll filled it to its cap, and with a cap of 4 % of its health a Toll, tier 3 still stood at
  195,001 of 200,000 with 8,000 shield every 6 s. Now it comes only at a skull.
- **One point of shield a dollar** made the Vault up to 40 % of its health at tier 1 and about 1 % at tier 5, since its
  health grows faster from tier to tier than a player's cash (tier 1: 12,000 health at about round 40 with some $20,000;
  tier 5: 1.9 million at about round 120 with some $650,000). Hence `ShieldPerCash` by tier.
- **The Payout was half again** what it took; too much, so a fifth since 2026-11-22.
- **Every tier sent MOABs**, no threat from tier 3 on; bigger ones since 2026-11-22.
- **A longer freeze at a skull** was tried on 2026-12-26 and left out. The towers are frozen for the 3 s in which it can't be
  hurt, so the freeze costs them little. With 5 s, half of six towers in reach took 12 % less off the shield; but in
  `GildebloonMixedTest`, with one strong tower and Elite's seven skulls close after each other, 4 and 5 s both turned a sure
  win into a sure loss.

## Looks that didn't work

- What it took showed only as "-$700" next to the Vault, far from the cash; now it shows at the cash too (2026-11-22).
- The effect round the map's edges was a band of molten gold with drips and coins: too much. Laid on the map's ground it went
  askew and hid under walls.
- The flat padlock read as a crate from the game's camera. It stays as the fallback without its file.
- Tax Collectors at about 60 % of a MOAB's size looked odd, and the game's glue lay off them.
- Fire as cones and laser shock as thin pink lines didn't read as either.
- The game's URP Unlit set to blend came out as a dark, solid film: see-through parts use Unity's `Sprites/Default`.

## What it cost

`GildebloonCostTest` on 2026-11-22: 0.9 ms a frame, 0.78 of it the look: looking through all of the boss's renderers every
frame (0.40 ms), looking through the game's overlays (0.17 ms) and posing all 271 parts of its body (0.18 ms). After looking
through them only now and then and moving only the parts whose pose changed: 0.5 ms, the look 0.41. Mod Helper's panels and
texts are never quite freed, which cost about 1.2 MB a match until the HUD became a template made once a session. Reading the
body's file straight from the gzip stream took 6 s at the main menu; unpacked into memory first, 50 ms.
