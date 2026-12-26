using System;
using System.Collections;
using System.Linq;
using Il2CppAssets.Scripts.Data.Boss;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

/// <summary>
/// What Gildebloon costs (#25): a busy Elite match (glue, fire, a sticky bomb, a skull with padlocks, Tax Collectors and
/// coins flying) a few times over. Logs what each of its per-frame parts takes, and checks that nothing piles up from
/// match to match: the game's meshes, materials, textures, sprites and objects, and memory.
/// </summary>
[FullSuiteOnly("eight busy matches, Gildebloon's and Bloonarius's, measuring time and memory")]
public class GildebloonCostTest : GildebloonTest
{
    private const int Games = 3;

    protected override IEnumerator RunOn()
    {
        var gildebloon = 0.0;
        yield return Matches(Gildebloon.Boss, grown => gildebloon = grown);
        // the same with the game's own boss: the game's memory grows from match to match by itself
        var bloonarius = 0.0;
        yield return Matches(BossType.Bloonarius, grown => bloonarius = grown);
        // Only logged: the game's (Il2Cpp) memory swings by several MB from run to run (Bloonarius 11.6 MB a match in one
        // run, 3.6 in the next, 2026-11-22), too much to tell 1 MB; what is checked is what can't swing: the counts of
        // the game's objects, managed memory, and the HUD's template made once
        Log($"the game's memory a match: Gildebloon {gildebloon:0.00} MB, Bloonarius {bloonarius:0.00} MB");
    }

    /// <summary>A match to fill the caches (meshes, materials, the HUD's templates), then <see cref="Games"/> more, measured</summary>
    private IEnumerator Matches(BossType boss, System.Action<double> gameGrown)
    {
        yield return Match(boss, boss == Gildebloon.Boss);
        var templates = GildebloonHud.TemplatesMade;
        var before = new System.Collections.Generic.Dictionary<string, int>();
        var (managed, game) = (0.0, 0.0);
        yield return Measure(before, (m, g) => (managed, game) = (m, g));
        for (var i = 0; i < Games; i++) yield return Match(boss, false);
        var after = new System.Collections.Generic.Dictionary<string, int>();
        var (managedAfter, gameAfter) = (0.0, 0.0);
        yield return Measure(after, (m, g) => (managedAfter, gameAfter) = (m, g));

        var grown = before.Keys.Select(key => (key, per: (after[key] - before[key]) / (double) Games)).ToList();
        Log($"{boss} per match: {string.Join(", ", grown.Select(g => $"{g.key} {g.per:+0.0;-0.0;0}"))}; " +
            $"{(managedAfter - managed) / Games:0.000} MB managed, {(gameAfter - game) / Games:0.00} MB game memory");
        gameGrown((gameAfter - game) / Games);
        if (boss != Gildebloon.Boss) yield break;
        // the HUD is copied from a template made once, not made with Mod Helper each match (about 1.2 MB a match)
        AssertEquals(GildebloonHud.TemplatesMade, templates, "The HUD's template isn't made again each match");
        foreach (var (key, per) in grown)
            Assert(per <= (key == "GameObject" ? 5 : 1), $"{key}s pile up: {per:0.0} more after each match");
        Assert((managedAfter - managed) / Games < 0.5, $"Managed memory grows by {(managedAfter - managed) / Games:0.00} MB a match");
    }

    private IEnumerator Match(BossType bossType, bool timeIt)
    {
        var options = new BossOptions {Boss = bossType, Elite = true, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 50000;
        dcm.bloonModifiers.healthMultipliers.boss = 20;
        dcm.bloonModifiers.bossSpeedMultiplier = 0.3f;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        yield return UntilBossArrives($"Elite {bossType} arriving");
        var boss = manager.CurrentBoss!;
        var position = boss.Position;
        var model = InGame.instance.GetGameModel();
        CreateTowerAt(bridge, new Vector2(position.X + 22, position.Y + 22), model.GetTowerFromId("GlueGunner-300"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X - 22, position.Y + 22), model.GetTowerFromId("NinjaMonkey-004"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X, position.Y - 28), model.GetTowerFromId("WizardMonkey-030"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X + 25, position.Y - 25), model.GetTowerFromId("BananaFarm"), costOverride: 0);
        yield return new WaitForSecondsRealtime(3);
        var repossessions = GildebloonHud.Repossessions;
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.86f));
        if (bossType == Gildebloon.Boss)
            yield return WaitFor(() => GildebloonHud.Repossessions > repossessions && GildebloonSeizeLook.PadlockCount > 0, "A Repossession", 10);
        yield return new WaitForSecondsRealtime(1);

        if (timeIt)
        {
            var gildebloon = BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>();
            var start = FrameTicks(gildebloon);
            var frames = 0;
            var began = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - began < 4)
            {
                frames++;
                yield return null;
            }
            var ms = (FrameTicks(gildebloon) - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames;
            Log($"a frame ({frames} frames): {ms:0.000} ms");
            // 2026-11-22: 0.9 ms before looking through the body only now and then and posing only parts that move
            // 0.42-0.49 without a window at 700 frames a second, 0.63-0.76 in one at 100 (2026-12-26): what it does so many
            // times a second is spread over fewer frames there
            var most = Application.isBatchMode ? 0.7 : 1;
            Assert(ms < most, $"Gildebloon takes {ms:0.000} ms a frame");
        }
        yield return ToMainMenu();
    }

    private static IEnumerator Measure(System.Collections.Generic.Dictionary<string, int> counts, System.Action<double, double> found)
    {
        yield return new WaitForSecondsRealtime(1);
        var unload = Resources.UnloadUnusedAssets();
        while (!unload.isDone) yield return null;
        for (var i = 0; i < 6; i++)
        {
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            Il2CppSystem.GC.Collect();
            yield return null;
        }
        counts["Mesh"] = Resources.FindObjectsOfTypeAll<Mesh>().Length;
        counts["Material"] = Resources.FindObjectsOfTypeAll<Material>().Length;
        counts["Texture2D"] = Resources.FindObjectsOfTypeAll<Texture2D>().Length;
        counts["Sprite"] = Resources.FindObjectsOfTypeAll<Sprite>().Length;
        counts["GameObject"] = Resources.FindObjectsOfTypeAll<GameObject>().Length;
        found(System.GC.GetTotalMemory(true) / 1048576.0, Il2CppSystem.GC.GetTotalMemory(false) / 1048576.0);
    }
}

/// <summary>
/// What Gildebloon costs with many projectiles out, as late in a game (#44): it looks through them for acid only when a
/// tower throws it, and then only now and then
/// </summary>
[FullSuiteOnly("fills the map with projectiles, measuring time")]
public class GildebloonProjectileCostTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var dcm = WeakBossDcm();
        dcm.bloonModifiers.healthMultipliers.boss = 1000;
        dcm.bloonModifiers.bossSpeedMultiplier = 0.1f;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"}));
        var bridge = InGame.instance.bridge;
        yield return UntilBossArrives();
        var model = InGame.instance.GetGameModel();
        for (var i = 0; i < 30; i++)
            CreateTowerAt(bridge, new Vector2(-60 + i % 6 * 25, -60 + i / 6 * 25), model.GetTowerFromId("TackShooter-204"), costOverride: 0);
        bridge.SetFastForward(true);
        InGame.instance.SpawnBloons("Ceramic", 200, 5);
        yield return WaitFor(() => InGame.instance.GetProjectiles().Count >= 500, "500 projectiles", 20);
        yield return Time("without acid towers");
        // away from Gildebloon, so no look ends early on its potion
        CreateTowerAt(bridge, new Vector2(120, -90), model.GetTowerFromId("Alchemist"), costOverride: 0);
        yield return new WaitForSecondsRealtime(1);
        yield return Time("with an Alchemist");
        yield return ToMainMenu();
    }

    private IEnumerator Time(string name)
    {
        InGame.instance.SpawnBloons("Ceramic", 200, 5);
        yield return new WaitForSecondsRealtime(1);
        var boss = BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>();
        // looked at all the way: how many are out at one moment swings between a hundred and a thousand
        var (projectiles, counts) = (0.0, 0);
        var nextCount = 0f;
        var start = FrameTicks(boss);
        var frames = 0;
        var began = UnityEngine.Time.realtimeSinceStartup;
        while (UnityEngine.Time.realtimeSinceStartup - began < 4)
        {
            frames++;
            if (UnityEngine.Time.realtimeSinceStartup >= nextCount)
            {
                nextCount = UnityEngine.Time.realtimeSinceStartup + 0.1f;
                projectiles += InGame.instance.GetProjectiles().Count;
                counts++;
            }
            yield return null;
        }
        var ms = (FrameTicks(boss) - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames;
        projectiles /= counts;
        Log($"{name}: {ms:0.000} ms a frame, {frames} frames, about {projectiles:0} projectiles, now {InGame.instance.GetBloons().Count} bloons");
        Assert(projectiles >= 200, $"Many projectiles are out: {projectiles:0}");
        // 2026-12-22: 0.6 ms, and 1.5 when it went through every projectile and bloon each frame; a busy frame varies by 0.1
        Assert(ms < 0.9, $"Gildebloon takes {ms:0.000} ms a frame {name}");
    }
}
