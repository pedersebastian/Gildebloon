using System;
using System.Collections;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

/// <summary>
/// A whole custom game with Gildebloon: both tiers spawn as Gildebloon, use their skulls with the Repossession and
/// the Tax Collectors, and the game is won
/// </summary>
public class GildebloonGameTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 2, SpawnRounds = "40,42"};
        AssertEquals(Menus.BossEditorSection.PlayProblem(BaseDcm(), options), null, "The setup can be played");
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(WeakBossDcm(), options));
        Assert(ExtraTiers.HasAllTiers(InGame.instance.GetGameModel(), options), "The match has Gildebloon's tiers");
        yield return PlayToVictory(options);
        yield return ToMainMenu();
    }
}

/// <summary>
/// Gildebloon as one tier of a setup with a boss per tier: the game's boss type goes from Lych to Gildebloon and back
/// </summary>
[FullSuiteOnly("plays a three-tier game with Lych, Gildebloon and Bloonarius to victory")]
public class GildebloonMixedTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        // Room between the rounds: a tier that is still alive when the next one is due ends the match
        var options = new BossOptions {Tiers = 3, SpawnRounds = "40,42,47", TierBosses = "Lych,GildebloonElite,Bloonarius"};
        Assert(options.UsesModBoss, "The setup has Gildebloon");
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(WeakBossDcm(), options));
        // Gildebloon is one tier of three: the match's towers get its changes all the same (#11)
        var match = InGame.instance.GetGameModel();
        Assert(Gildebloon.HasTarnish(match.GetTowerFromId("Alchemist")), "A match with Gildebloon as one tier has Tarnish");
        Assert(Gildebloon.HasCashGuard(match.GetTowerFromId("MonkeyVillage-003")), "A match with Gildebloon as one tier has the guard");
        yield return PlayToVictory(options);
        yield return ToMainMenu();
    }
}

/// <summary>
/// Gildebloon's own rounds, Gold Rush (#25): with Boss Event Rounds a Gildebloon match plays all 140 of them, as the
/// mod brings them, and freeplay after; without, the default rounds; in CHIMPS the CHIMPS events' rounds, unless the
/// setup picks the boss's own. In Advanced Mode a Gildebloon tier gets its own boss round.
/// </summary>
[FullSuiteOnly("compares Gold Rush's rounds with the game's in five games")]
public class GildebloonRoundsTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var defaults = Il2CppAssets.Scripts.Data.GameData.Instance.RoundSetByName("DefaultRoundSet").rounds;
        var gold = ChimpsRoundSet.Parse(BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>().RoundSetJson!);
        string Mine(ChimpsRoundSet.Round round) => string.Join(" ", round.Groups.Select(g => $"{g.Count}x{g.Bloon}@{g.Start * 60f:0}"));
        string Game(Il2CppAssets.Scripts.Models.Rounds.RoundModel round) => string.Join(" ", round.groups.Select(g => $"{g.count}x{g.bloon}@{g.start:0}"));
        Il2CppAssets.Scripts.Models.Rounds.RoundModel[] Match() => InGame.instance.GetGameModel().roundSet.rounds.ToArray();

        var on = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40", BossEventRounds = true};
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(BaseDcm(), on));
        var rounds = Match();
        AssertEquals(rounds.Length, defaults.Length, "As many rounds as the default, freeplay after them");
        foreach (var number in new[] {11, 39, 63, 79, 119, 139})
        {
            AssertEquals(Game(rounds[number - 1]), Mine(gold[number - 1]), $"Round {number} is Gold Rush's");
        }
        Log($"round 39: {Game(rounds[38])}");
        yield return ToMainMenu();

        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(BaseDcm(), on with {BossEventRounds = false}));
        AssertEquals(Game(Match()[38]), Game(defaults[38]), "Without Boss Event Rounds the default round 39");
        yield return ToMainMenu();

        var chimps = BaseDcm();
        chimps.mode = BossOptions.ChimpsMode;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(chimps, on));
        AssertEquals(Game(Match()[38]), Mine(ChimpsRoundSet.Rounds(BossOptions.ChimpsBossRoundSet)[38]), "CHIMPS plays the CHIMPS events' rounds");
        yield return ToMainMenu();
        chimps = BaseDcm();
        chimps.mode = BossOptions.ChimpsMode;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(chimps, on with {ChimpsRounds = ChimpsRounds.Own}));
        AssertEquals(Game(Match()[38]), Mine(gold[38]), "CHIMPS with the boss's own rounds plays Gold Rush");
        yield return ToMainMenu();

        // Advanced Mode: Lych's rounds, and Gildebloon's own boss round for its tier
        var mixed = new BossOptions {Tiers = 2, SpawnRounds = "40,60", TierBosses = "Lych,Gildebloon", BossEventRounds = true};
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(BaseDcm(), mixed));
        AssertEquals(Game(Match()[59]), Mine(gold[59]), "Gildebloon's tier has its own boss round");
        yield return ToMainMenu();
    }
}

/// <summary>
/// Gildebloon never stands still for a player with a lot of cash and weak towers (#25): its health goes down between
/// skulls. A shield from every Toll once made tier 3 stand at 195,001 of 200,000 (2026-11-22); Tolls give none now.
/// </summary>
[FullSuiteOnly("plays a rich game with one weak tower until its health drops")]
public class GildebloonNoStallTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 1_000_000;
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));

        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        bridge.SetFastForward(true);
        bridge.StartRound();
        yield return WaitFor(() => manager.CurrentBoss != null, "Gildebloon arriving", 90);
        var boss = manager.CurrentBoss!;
        var position = boss.Position;
        CreateTowerAt(bridge, new Vector2(position.X + 20, position.Y + 20), InGame.instance.GetGameModel().GetTowerFromId("DartMonkey"), costOverride: 0);

        // Three Tolls of 2 % of a million go by, and still every hit takes health
        var start = boss.health;
        yield return WaitFor(() => GildebloonBrain.TotalStolen >= 3 * 1_000_000 * GildebloonBrain.TollShare * 0.85, "Three Tolls", 60);
        Log($"health {start} -> {boss.health}, shield {Armour(boss)}, stolen {GildebloonBrain.TotalStolen}");
        AssertEquals(Armour(boss), 0f, "Tolls give no shield, however rich the player");
        Assert(boss.health < start, $"A Dart Monkey hurts it while the player is rich: {start} -> {boss.health}");
        yield return ToMainMenu();
    }
}

/// <summary>
/// The Vault comes back with the round: after Retry Last Round and in a continued game it holds what it held when the
/// round was saved, not what the shield would give
/// </summary>
public class GildebloonVaultRetryTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 20000;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));

        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        bridge.SetFastForward(true);
        bridge.StartRound();
        yield return WaitFor(() => manager.CurrentBoss != null, "Gildebloon arriving", 90);
        yield return WaitFor(() => GildebloonBrain.Stolen > 0, "A theft", 30);

        // Rounds until one is saved with cash in the Vault
        var saved = 0d;
        var start = Time.realtimeSinceStartup;
        while ((saved = SavedVault()) <= 0)
        {
            if (Time.realtimeSinceStartup - start > 180) Fail("No round was saved with cash in the Vault");
            if (!bridge.AreRoundsActive()) bridge.StartRound();
            yield return null;
        }
        Log($"saved with ${saved} in the Vault");

        yield return RetryLastRound(() => saved = SavedVault());
        Assert(saved > 0, "The round retried has cash in the Vault");
        yield return WaitForEachFrame(() => GildebloonBrain.Active, "Gildebloon coming back", 30);
        AssertEquals(GildebloonBrain.Stolen, saved, "The Vault after Retry Last Round");
        Assert(GildebloonBrain.TotalStolen >= saved, "What was stolen in the match is kept too");

        yield return ToMainMenu();
        saved = SavedVault();
        Assert(saved > 0, "The round continued has cash in the Vault");
        yield return ContinueSavedGame();
        yield return WaitForEachFrame(() => GildebloonBrain.Active, "Gildebloon in the continued game", 60);
        AssertEquals(GildebloonBrain.Stolen, saved, "The Vault of the continued game");
        yield return ToMainMenu();
    }

    /// <summary>What the Vault held in the last saved round, or 0 when no round is saved yet or that round has none</summary>
    private static double SavedVault() =>
        HasSavedGame && SavedBossState(BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>()) is { } state
            ? double.Parse(state.Split('|')[2], System.Globalization.CultureInfo.InvariantCulture)
            : 0;
}

/// <summary>
/// Losing to Gildebloon: the defeat screen names it and shows its portrait, not Bloonarius's (#25)
/// </summary>
public class GildebloonDefeatTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Elite = true, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.lives = dcm.startRules.maxLives = 1;
        dcm.bloonModifiers.bossSpeedMultiplier = 10;
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        Il2CppAssets.Scripts.Unity.UI_New.GameOver.BossDefeatScreen? found = null;
        yield return LoseAndOpenDefeatScreen(screen => found = screen);
        var texts = string.Join(" | ", found!.GetComponentsInChildren<Il2CppTMPro.TMP_Text>(true)
            .Select(text => text.Shown()).Where(text => !string.IsNullOrWhiteSpace(text)));
        Log($"defeat screen: {texts}");
        Assert(texts.Contains(Gildebloon.Name, StringComparison.OrdinalIgnoreCase), $"The defeat screen names Gildebloon: {texts}");
        Assert(!texts.Contains(CbcApi.NameOf(CbcApi.HostOf(Gildebloon.Boss)), StringComparison.OrdinalIgnoreCase),
            $"The defeat screen doesn't name Bloonarius: {texts}");
        yield return Screenshot("gildebloon-defeat");
        yield return ToMainMenu();
    }
}

/// <summary>
/// What is saved with a round and read back: the same in every culture, and a state that isn't its own is ignored
/// </summary>
public class GildebloonSavedStateTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            // decimals with a comma; the game has no other culture than the invariant one to pick from
            var comma = (System.Globalization.CultureInfo) System.Globalization.CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            comma.NumberFormat.NumberGroupSeparator = ".";
            System.Globalization.CultureInfo.CurrentCulture = comma;
            AssertEquals(1.5.ToString(), "1,5", "A decimal in the culture of the test");
            foreach (var state in new[] {"1|2|300.5|1500.25", "1|0|0|500", "1|5|0|12"})
            {
                GildebloonBrain.Reset();
                AssertEquals(GildebloonBrain.Save(), null, "The state of a match with nothing stolen");
                GildebloonBrain.Resume(state);
                AssertEquals(GildebloonBrain.Save(), state, "The state saved again");
            }

            foreach (var state in new[] {null, "", "x", "2|1|300|300", "1|1|300", "1|one|300|300", "1|1|300|", "1|1|300|300|4"})
            {
                GildebloonBrain.Reset();
                GildebloonBrain.Resume(state);
                AssertEquals(GildebloonBrain.Save(), null, $"The state after {state ?? "null"}, which isn't one");
            }
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
            GildebloonBrain.Reset();
        }
        yield break;
    }
}

/// <summary>
/// The brain is made to forget the match and read its state while the shield is up (#4), as a continued game does: it has the
/// saved Vault again, and CBC keeps the shield and the seconds it had left.
/// </summary>
[FullSuiteOnly("waits out a shield that was brought back")]
public class GildebloonShieldResumedTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        yield return SpawnGildebloon(50_000);
        var bridge = InGame.instance.bridge;
        var boss = CurrentBoss;
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => Armour(boss) > 0, "The skull's shield", 10);
        yield return new WaitForSecondsRealtime(0.5f);
        var (shield, vault, total, state) = (Armour(boss), GildebloonBrain.Stolen, GildebloonBrain.TotalStolen, GildebloonBrain.Save());
        var left = GildebloonBrain.ShieldSecondsLeft;

        GildebloonBrain.Reset();
        GildebloonBrain.Resume(state);
        yield return WaitForEachFrame(() => GildebloonBrain.Active, "Gildebloon taken over", 5);
        Log($"shield {Armour(boss)}, {GildebloonBrain.ShieldSecondsLeft:0.0} s, vault {GildebloonBrain.Stolen}");
        AssertEquals((Armour(boss), GildebloonBrain.Stolen, GildebloonBrain.TotalStolen), (shield, vault, total), "Shield, Vault and all it stole");
        Assert(GildebloonBrain.ShieldLeft > 0.99f && GildebloonBrain.ShieldSecondsLeft <= left && GildebloonBrain.ShieldSecondsLeft > left - 1, $"The bar shows the shield, with the {left:0.0} s it had");
        left = GildebloonBrain.ShieldSecondsLeft;

        var start = bridge.Simulation.time.elapsed;
        bridge.SetFastForward(true);
        yield return WaitForEachFrame(() => Armour(boss) <= 0, "The shield running out", 20);
        var lasted = (bridge.Simulation.time.elapsed - start) / (float) BossTimer.FramesPerSecond;
        Assert(Math.Abs(lasted - left) < 1, $"It lasted the {left:0.0} s it had left: {lasted:0.0}");
        yield return ToMainMenu();
    }
}

/// <summary>
/// A game saved before CBC 2.19.0 comes back with a shield in Gildebloon's own armour layer, which nothing would take away: it is
/// gone as soon as Gildebloon is seen, other armour stays, and the next skull gives a shield as always (#67)
/// </summary>
public class GildebloonOldShieldTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        yield return SpawnGildebloon(50_000);
        var boss = CurrentBoss;
        foreach (var id in new[] {"GildeVault", "SomeoneElses"})
        {
            boss.AddArmourLayer(new Il2CppAssets.Scripts.Simulation.Bloons.BloonArmour {id = id, amount = 700, original = 700});
        }
        GildebloonBrain.Reset();
        GildebloonBrain.Resume("1|1|300|500");
        yield return WaitForEachFrame(() => GildebloonBrain.Active, "Gildebloon taken over", 5);
        var layers = new System.Collections.Generic.List<string>();
        foreach (var layer in boss.armour) layers.Add(layer.id);
        AssertEquals(string.Join(",", layers), "SomeoneElses", "The armour of a game saved before the update");
        Assert(GildebloonBrain.Stolen >= 300, "The Vault that was saved with it");

        boss.armour.Clear();
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => GildebloonBrain.ShieldLeft > 0, "The skull's shield", 10);
        Assert(GildebloonBrain.ShieldSecondsLeft < 20, $"It has a time: {GildebloonBrain.ShieldSecondsLeft:0.0} s");
        yield return ToMainMenu();
    }
}
