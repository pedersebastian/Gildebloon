# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Mod Helper's mod browser offers to download Custom Boss Challenge together with Gildebloon, when you don't have it.

## [0.2.0] - 2026-12-29

### Added

- The Vault has a bar that fills until the next Toll and turns red just before it, so you can see when to spend.
- The amount in the Vault lights up green when Elite earns Interest.

### Changed

- The version is 0.2.0.
- Custom Boss Challenge shows the Vault, the shield's bar and a seized tower's time left (#68). The Vault is under the boss's
  health bar and stays there while a tower is selected. What went into it last shows beside the amount.
- Tiers 6 to 10 go from a gold glow to a platinum one (#69). Their stars and tier number go from dark brown to dark blue.
- Amounts taken at about the same time no longer lie on top of each other at your cash: the newest is at the top and the
  others move down. The Vault shows them as one sum.
- Needs Custom Boss Challenge 2.19.0 or newer, which now does the shield, the dash, the slower speed and the cash (#67).
- The shield is gone after Retry Last Round and in a continued game, as frozen towers are. The Vault is still kept.
- Gildebloon takes no Toll in the moment it lies beaten, before the Payout.
- The README says how to install the mod, and no longer that it isn't released.
- Gildebloon takes less time a frame late in a game, with many projectiles out (#44).
- Skittish no longer sends Gildebloon out of the exit: near it the dash is shorter or doesn't come (#46).
- The mod is marked as made for BTD6 58.2, the version it is tested in (#48).
- For developers: the in-game tests use only Custom Boss Challenge's boss API and its test helpers, and there is a contract
  test for the normal and the Elite boss (#70).
- For developers: Gildebloon's models are made with Custom Boss Challenge's `BossModels` (#69).
- For developers: the in-game tests are in a file for each area instead of one, and there are new ones for Skittish's rest
  between dashes, a shield that is broken or brought back, a Repossession's reach, Elite's thefts, a player with no cash
  and the saved state. A unit test checks that every language has every text.
- For developers: an in-game test checks Gildebloon's texts in other languages: that every letter shows, in the right order,
  inside its box and clear of the line under it. `CBC_LANGUAGES` picks the languages.
- Custom Boss Challenge's website is given Gildebloon's portraits and a link to this mod, and is no longer told to hide it
  (#47).
- For developers: how to build and test is in `CONTRIBUTING.md`, `docs/gildebloon.md` tells how the mod works now and
  `docs/history.md` what was tried on the way. `tools/Run-Tests.ps1` runs the in-game tests with a watchdog that ends a game
  that hangs and goes on with the tests that are left.
- For developers: new in-game tests for the screen in five formats and as the window is resized, the bar to the next Toll,
  several thefts at once, every tier from 1 to 5, several maps, and many matches left halfway. Unit tests check the
  README's numbers and links.
- For developers: the in-game tests of what Gildebloon costs a frame can be run in a window too, and count projectiles all
  the way instead of twice.

### Fixed

- Tiers 6 to 10 always have their glow. Now and then Gildebloon stayed plain, and smaller than it should be, for the whole fight.
- Skittish no longer sends Gildebloon out of the exit on Enchanted Glade and Spa Pits, and works on the whole of Workshop,
  where it never dashed before. Checked on every map.
- The shield from a skull is at most 10 % of Gildebloon's health (Elite 15 %) whatever the challenge sets the bosses' health
  to. Before, a boss with twice the health had a shield of up to 20 %, and one with five times the health 50 %. It also
  holds with any amount of cash.
- On 16:10 screens the Vault no longer covers the settings button and the end of the health bar, and what went into it no
  longer goes under the shop.
- In Arabic the Repossession banner is the right way up. Before, its lines came in reverse order with `<size=60%>` among
  them, and the title "Repossession!" was cut off.
- Gildebloon's amounts are written like the player's own cash in every language: `$12.345` in German and `$12 345` in
  Norwegian, for example. Before, they were always `$12,345`.
- Very large amounts fit in the Vault and beside it. Before, `$999,999,999` was cut off.
- The Repossession banner's lines are further apart: in French, Norwegian, Polish and Spanish the accents ran into the line
  above.
- Tarnish works: hits from the Alchemist do 50% more damage to Gildebloon. The game skipped the bonus, so they did only
  their own damage. The README says that the Glue Gunner, whose damage to it is over time, gets no bonus (#61).
- Every upgrade that can make money does half damage to Gildebloon. Some did all of it: Engineer x-x-4, Heli Pilot x-4-x,
  Super Monkey 4-x-x, Druid x-4-x, Desperado x-4-x, the Sniper paragon and Obyn from level 5 (#61).
- Gildebloon bursts into coins where it was beaten. Before, its end played far off the map and it just disappeared.
  Its end after a leak is on the map too, but the Game Over screen covers most of it (#51).
- An animation waiting its turn when Gildebloon goes no longer plays after its end (#37).
- The tarnish on the gold flashes when an Alchemist's potion hits, in fast forward too, where most hits were missed.
- A Tax Collector that is beaten or leaks shrinks away in a spray of coins (#41).
- On fast forward the animations and coins follow the game's speed. Before, they ran at the speed squared (#38).
- Gildebloon flinches when it is hurt at the higher tiers too, not only at a huge hit in a single frame (#43).
- Elite's Interest animation plays to its end and no longer cuts off the Toll (#49).
- An animation that waits for another now plays after it: the smug look after a big Toll, and a Tax Collector popping
  out of the door after a Repossession (#49).
- The shield bar goes when Gildebloon leaks or is gone with its shield up (#39).
- The shield is seen on Gildebloon: a golden shell grows round it after a skull's Repossession, stays while the shield
  is up and shatters as it goes (#40).
- A Bloonarius that comes after Gildebloon in Advanced Mode, at tier 6 and up, keeps its own size (#42).
- A seized Banana Farm keeps its gold outline when it is upgraded (#45).
- The gold glow round the screen follows the edges when the game's window changes size (#50).

## [0.1.0] - 2026-12-22

### Added

- Gildebloon, a golden vault boss for Custom Boss Challenge, as a mod of its own.
- After a free retry or in a continued game, its Vault holds what it held in the round you go back to (#4).
- Pictures from the game in the README: Repossession, a Tax Collector and the victory screen, and both portraits.
- CodeQL checks the C# code and the workflows on every push to master and pull request, and once a week (#6).

### Changed

- Needs Custom Boss Challenge 2.18.0, the first release other mods can add bosses to. An older one leaves Gildebloon
  out and says why in the log.
- Its damage states are easy to tell apart now: big dark dents, then cracks, a plaster and the door
  hanging open, then grime, a black eye and a broken crown. Before, they hardly showed in the game (#24).
- The shield bar from a Repossession sits under the skulls, like Diamondback's bar, instead of under the Vault. It
  stays on screen while a tower is selected (#27).
- The Build workflow runs on every push, tag and pull request, and builds against the Custom Boss Challenge release
  that MinCbcVersion names, downloaded from GitHub. Before, it only ran by hand and couldn't build.
- A release (a tag) is only made when the tag matches the version in ModHelperData.cs and the in-game tests passed on
  that code, like in Custom Boss Challenge. The build is pinned to the MelonLoader and Mod Helper in thunderstore.toml,
  and needs Mod Helper 3.6.9, as Custom Boss Challenge 2.18.0 does. It is released on GitHub only, not on Thunderstore.
- The mod's icon is Gildebloon itself instead of the one that came with the mod template, and the README says which
  game it is for and that it is fan-made (#6).
- The version is 0.1.0, the first release.
- Its timers, hits, skulls, seized towers and damage changes use Custom Boss Challenge 2.18.0's boss API instead of code
  of its own; it plays as before (#25).
- An in-game test plays tiers 6 and 10, normal and Elite: look, Toll, Repossession and the number of Tax Collectors,
  which grows by half of tier 5's for each tier above it (#25).
- An in-game test checks that towers seized at a skull are held until their time is up, and then free (#25).

### Fixed

- Tarnish and the guard against cash towers change the towers only in matches with Gildebloon, not in every game (#11).
- Elite earns no Interest in CHIMPS, so the Payout there is only what Gildebloon took, as the docs said (#3).
- The notes and code comments no longer mention an Experimental switch and setting the mod doesn't have (#1), and name
  all four Tax Collectors, not two (#2).

[unreleased]: https://github.com/pedersebastian/Gildebloon/compare/0.2.0...HEAD
[0.2.0]: https://github.com/pedersebastian/Gildebloon/compare/0.1.0...0.2.0
[0.1.0]: https://github.com/pedersebastian/Gildebloon/compare/23f8660faace556ac0203d63cbbe804b7a3b46cd...0.1.0
