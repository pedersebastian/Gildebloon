using System;
using System.Collections;
using System.Linq;
using Il2CppAssets.Scripts.Unity;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

/// <summary>
/// Base for the tests that play Gildebloon: its models and its look are there before the test starts
/// </summary>
public abstract class GildebloonTest : BossModTest
{
    protected sealed override IEnumerator Run()
    {
        Gildebloon.Register(Game.instance.model);
        GildebloonLook.Load();
        yield return RunOn();
    }

    protected abstract IEnumerator RunOn();

    /// <summary>
    /// Plays until the game is won, checking that each tier spawns the boss the options give it, with the game's boss
    /// type and boss data set for it
    /// </summary>
    protected IEnumerator PlayToVictory(BossOptions options, float timeout = 300)
    {
        var manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;
        var gameModel = InGame.instance.GetGameModel();
        PlaceStrongTower(gameModel.GetTowerFromId("DartMonkey"));
        InGame.instance.bridge.SetFastForward(true);

        var highest = 0;
        var collectors = 0;
        var skulls = 0;
        var invulnerable = false;
        var start = Time.realtimeSinceStartup;
        while (!InGame.instance.bridge.Simulation.gameWon)
        {
            if (InGame.instance.bridge.Simulation.GameOver) Fail($"Lost on round {InGame.instance.bridge.GetCurrentRound() + 1}");
            if (Time.realtimeSinceStartup - start > timeout) Fail($"No victory after {timeout}s; highest tier {highest}");

            var boss = manager.CurrentBoss;
            if (manager.CurrentBossTier > highest && boss != null)
            {
                highest = manager.CurrentBossTier;
                var (type, elite) = options.BossOf(highest);
                AssertEquals(boss.bloonModel.id, options.BossId(highest), "Spawned boss");
                AssertEquals(manager.sim.model.bossBloonType, CbcApi.NameOf(type), $"Boss type of tier {highest}");
                AssertEquals(InGameData.CurrentGame.bossData.bossBloon, CbcApi.HostOf(type), $"Boss data of tier {highest}");
                Log($"tier {highest}: {boss.bloonModel.id}, {boss.health} health");

                var ui = UnityEngine.Object.FindObjectOfType<Il2CppAssets.Scripts.Unity.UI_New.InGame.Races.BossUI>();
                AssertNotNull(ui, "The game's boss panel");
            }

            if (boss != null && Gildebloon.IsGildebloon(boss.bloonModel.id))
            {
                skulls = Math.Max(skulls, InGame.instance.bridge.GetCurrentBossSkull());
                invulnerable |= boss.IsInvulnerable;
            }

            collectors = Math.Max(collectors, InGame.instance.GetBloons().Count(bloon => Gildebloon.IsCollector(bloon.bloonModel.id)));

            if (!InGame.instance.bridge.AreRoundsActive()) InGame.instance.bridge.StartRound();
            yield return null;
        }

        AssertEquals(highest, options.Tiers, "Won with the last tier");
        Log($"won; skulls used {skulls}, most Tax Collectors at once {collectors}, invulnerable at a skull {invulnerable}");
        Assert(skulls > 0, "Gildebloon used its skulls");
        Assert(collectors > 0, "Gildebloon sent Tax Collectors at a skull");
        Assert(invulnerable, "Gildebloon can't be hurt for a moment at a skull");
    }

    /// <summary>
    /// Starts the round and plays it on fast forward until the boss arrives, then at normal speed, for tests that watch
    /// the boss rather than play through: round 39 at normal speed took most of their time
    /// </summary>
    protected IEnumerator UntilBossArrives(string what = "Gildebloon arriving")
    {
        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        bridge.SetFastForward(true);
        bridge.StartRound();
        yield return WaitForEachFrame(() => manager.CurrentBoss != null, what, 90);
        bridge.SetFastForward(false);
    }

    /// <summary>
    /// A match with Gildebloon at tier 1, already on the map and slow, at its full health or <paramref name="health"/> times
    /// it: for tests of what it does, which need no round before it
    /// </summary>
    protected IEnumerator SpawnGildebloon(double cash, bool elite = false, float health = 1)
    {
        var dcm = WeakBossDcm();
        dcm.disableDoubleCash = true;
        dcm.bloonModifiers.healthMultipliers.boss = health;
        dcm.bloonModifiers.bossSpeedMultiplier = 0.2f;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm,
            new BossOptions {Boss = Gildebloon.Boss, Elite = elite, Tiers = 1, SpawnRounds = "40"}));
        // set here and not in the start rules: exactly this much, none too
        InGame.instance.bridge.SetCash(cash, -1);
        InGame.instance.bridge.Simulation.map.spawner.bossBloonManager.SpawnBoss(1, false);
        yield return WaitForEachFrame(() => GildebloonBrain.Active, "Gildebloon on the map", 10);
    }

    protected static Il2CppAssets.Scripts.Simulation.Bloons.Bloon CurrentBoss =>
        InGame.instance.bridge.Simulation.map.spawner.bossBloonManager.CurrentBoss!;

    private static GildebloonBoss Mod => BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>();

    /// <summary>The Vault, CBC's panel for the boss, while it is on the screen, and its text and how full its gauge is</summary>
    protected static GameObject? Vault => PanelOnScreen(Mod);

    protected static Il2CppTMPro.TMP_Text VaultText => Vault!.transform.Find("Text").GetComponent<Il2CppTMPro.TMP_Text>();

    protected static float VaultGauge => Vault!.transform.Find("Gauge").GetComponent<UnityEngine.UI.Image>().fillAmount;

    /// <summary>CBC's line about the selected tower, while it is on the screen</summary>
    protected static Il2CppTMPro.TMP_Text? SeizedLine =>
        TowerTextOnScreen == null ? null : GameObject.Find("CustomBossTowerLine").GetComponent<Il2CppTMPro.TMP_Text>();

    /// <summary>The shield on the boss as the game has it, whoever put it there</summary>
    protected static float Armour(Il2CppAssets.Scripts.Simulation.Bloons.Bloon boss) => boss.HasArmour ? boss.CurrentArmourAmount : 0;

    /// <summary>
    /// How far along its path a boss leaks: its radius past the path's <c>leakDist</c>, but never past the path's end (Enchanted
    /// Glade and Spa Pits). On Workshop, whose track is several paths after each other, only the last has one, and the others
    /// have -1: there it goes on to the next at the end. Checked on all 89 maps of 58.2 (2026-12-26, <c>GildebloonMapsTest</c>).
    /// </summary>
    protected static float ExitOf(Il2CppAssets.Scripts.Simulation.Bloons.Bloon boss) =>
        boss.path.leakDist < 0 ? boss.path.Length : Math.Min(boss.path.leakDist + boss.bloonModel.radius, boss.path.Length);

    /// <summary>Hurts the boss as a tower does, which the game's skull trigger and the shield hear, unlike SetHealth</summary>
    protected static void Hurt(Il2CppAssets.Scripts.Simulation.Bloons.Bloon boss, float damage) =>
        boss.Damage(damage, null, false, false, false, null, Il2Cpp.BloonProperties.None, Il2Cpp.BloonProperties.None,
            false, true, true, true, new Il2CppSystem.Nullable<int>());

    /// <summary>A custom game that starts on round 39 with weak bosses and lives to spare</summary>
    protected static Il2CppAssets.Scripts.Models.ServerEvents.DailyChallengeModel WeakBossDcm()
    {
        var dcm = BaseDcm();
        dcm.startRules.round = 39;
        dcm.startRules.lives = dcm.startRules.maxLives = 5000;
        dcm.bloonModifiers.healthMultipliers.boss = 0.05f;
        dcm.disableMK = true;
        return dcm;
    }
}
