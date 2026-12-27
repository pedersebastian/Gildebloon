using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

/// <summary>
/// Every tier 1-5, normal and Elite, on the map: its health, the shares it takes, the shield it gets for them and the Tax
/// Collectors it sends at its first skull
/// </summary>
[FullSuiteOnly("spawns ten tiers and brings each to a skull")]
public class GildebloonEveryTierTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        foreach (var elite in new[] {false, true})
        {
            var dcm = WeakBossDcm();
            dcm.disableDoubleCash = true;
            dcm.bloonModifiers.healthMultipliers.boss = 1;
            dcm.bloonModifiers.bossSpeedMultiplier = 0.2f;
            yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions {Boss = Gildebloon.Boss, Elite = elite, Tiers = 5}));
            var bridge = InGame.instance.bridge;
            var manager = bridge.Simulation.map.spawner.bossBloonManager;
            for (var tier = 1; tier <= 5; tier++)
            {
                var id = Gildebloon.IdOf(elite, tier);
                bridge.SetCash(100_000, -1);
                manager.SpawnBoss(tier, false);
                yield return WaitForEachFrame(() => GildebloonBrain.Active, id, 10);
                var boss = CurrentBoss;
                AssertEquals(boss.bloonModel.maxHealth, (elite ? Gildebloon.EliteHealth : Gildebloon.Health)[tier - 1], $"{id}'s health");

                var before = GildebloonBrain.TotalStolen;
                yield return WaitForEachFrame(() => GildebloonBrain.TotalStolen > before, $"{id}'s Toll", 15);
                AssertEquals(GildebloonBrain.TotalStolen - before, Math.Floor(100_000 * (elite ? GildebloonBrain.EliteTollShare : GildebloonBrain.TollShare)), $"{id}'s Toll");
                AssertEquals(GildebloonBrain.Armour(boss), 0f, $"{id}'s shield after a Toll");

                var (cash, stolen, frames) = (bridge.GetCash(-1), GildebloonBrain.TotalStolen, bridge.Simulation.time.elapsed);
                var skull = (elite ? Gildebloon.EliteSkulls : Gildebloon.Skulls)[0];
                Hurt(boss, boss.bloonModel.maxHealth * (1 - skull + 0.01f));
                yield return WaitForEachFrame(() => GildebloonBrain.Armour(boss) > 0, $"{id}'s shield", 5);
                var seized = GildebloonBrain.TotalStolen - stolen;
                AssertEquals(seized, Math.Floor(cash * (elite ? GildebloonBrain.EliteSkullShare : GildebloonBrain.SkullShare)), $"What {id} takes at a skull");
                var most = Math.Ceiling(boss.bloonModel.maxHealth * (elite ? GildebloonBrain.EliteSkullShield : GildebloonBrain.SkullShield));
                var shield = Math.Min(Math.Round(seized * GildebloonBrain.ShieldPerCashFor(elite, tier)), most);
                Assert(Math.Abs(GildebloonBrain.Armour(boss) - shield) < 2, $"{id}'s shield is {shield}: {GildebloonBrain.Armour(boss)}");

                var (kind, count) = (Gildebloon.CollectorFor(elite, tier), Gildebloon.Collectors[tier - 1]);
                var seen = new HashSet<IntPtr>();
                yield return WaitForEachFrame(() =>
                {
                    foreach (var bloon in InGame.instance.GetBloons().Where(bloon => Gildebloon.IsCollector(bloon.bloonModel.id)))
                    {
                        AssertEquals(bloon.bloonModel.id, kind, $"{id}'s Tax Collector");
                        seen.Add(bloon.Pointer);
                    }
                    return seen.Count >= count;
                }, $"{id}'s {count} Tax Collectors", 20);
                yield return new WaitForSecondsRealtime(1.3f);
                AssertEquals(InGame.instance.GetBloons().Count(bloon => bloon.bloonModel.id == kind), count, $"No more than {count} come");
                Log($"{id}: {boss.bloonModel.maxHealth} health, {seized} at a skull for a shield of {shield}, {count} {kind}, {(bridge.Simulation.time.elapsed - frames) / 60f:0.0} s");

                foreach (var bloon in InGame.instance.GetBloons().ToList()) bloon.Destroy();
                yield return WaitFor(() => !GildebloonBrain.Active, $"{id} leaving", 5);
            }
            yield return ToMainMenu();
        }
    }
}

/// <summary>
/// On many maps Gildebloon has its look and its pile of money, dashes near the exit without leaving by it, and leaks where
/// the brain thinks the exit is. Each map has its own path, height and exit.
/// <c>CBC_MAPS=Quad,Ravine</c> picks the maps, <c>CBC_MAPS=2/6</c> takes the second sixth of all the game has.
/// </summary>
[FullSuiteOnly("a match on each of several maps")]
public class GildebloonMapsTest : GildebloonTest
{
    // several paths, a short one, one made of several after each other, and two whose exit is the path's very end
    private static readonly string[] Some = ["Quad", "Ravine", "Workshop", "EnchantedGlade", "SpaPits"];

    protected override IEnumerator RunOn()
    {
        var problems = new List<string>();
        foreach (var map in Picked())
        {
            var dcm = WeakBossDcm();
            dcm.map = map;
            dcm.bloonModifiers.healthMultipliers.boss = 1;
            dcm.bloonModifiers.bossSpeedMultiplier = 0.1f;
            yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"}));
            var sim = InGame.instance.bridge.Simulation;
            sim.map.spawner.bossBloonManager.SpawnBoss(1, false);
            yield return WaitFor(() => GildebloonBrain.Active && GildebloonLook.Look != null, $"Gildebloon and its look on {map}", 15);
            var boss = CurrentBoss;
            var exit = GildebloonBrain.ExitOf(boss);
            var pile = GildebloonMapLook.Pile != null;
            // the last path of the track, or one that goes on in another
            var last = boss.path.leakDist >= 0;
            boss.SetPath(boss.path, exit - 60, true);
            yield return new WaitForSecondsRealtime(0.4f);
            var (at, dashes) = (boss.DistanceTraveled, GildebloonBrain.Dashes);
            var there = !boss.IsDestroyed && !sim.GameOver;
            if (there) boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.87f));
            yield return new WaitForSecondsRealtime(0.5f);
            var (stayed, moved, dashed) = (!boss.IsDestroyed && !sim.GameOver, boss.DistanceTraveled - at, GildebloonBrain.Dashes - dashes);
            if (stayed) boss.SetPath(boss.path, exit + 5, true);
            for (var start = Time.realtimeSinceStartup; last && !boss.IsDestroyed && !sim.GameOver && Time.realtimeSinceStartup - start < 3;) yield return null;
            var right = (boss.IsDestroyed || sim.GameOver) == last;
            Log($"{map}: path {boss.path?.Length ?? 0:0}, exit {exit:0}, 60 before it {there}, dashed {dashed} for {moved:0.0}, still there {stayed}, {(last ? "leaks" : "goes on")} past it {right}, pile {pile}");
            if (!there || !stayed || dashed != 1 || Math.Abs(moved - 30) > 8 || !right || !pile)
                problems.Add($"{map}: 60 before the exit {there}, dashes {dashed}, moved {moved:0.0}, stayed {stayed}, {(last ? "leaks" : "goes on")} past it {right}, pile {pile}");
            yield return ToMainMenu();
        }
        AssertEquals(string.Join("\n", problems), "", "Maps where Gildebloon goes wrong");
    }

    private static string[] Picked()
    {
        var picked = System.Environment.GetEnvironmentVariable("CBC_MAPS");
        if (string.IsNullOrWhiteSpace(picked)) return Some;
        var parts = picked.Split('/');
        if (parts.Length != 2) return picked.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var all = Il2CppAssets.Scripts.Data.GameData.Instance.mapSet.Maps.items.Where(map => !map.isDebug && !map.isBrowserOnly).Select(map => map.id).ToList();
        var (part, of) = (int.Parse(parts[0]), int.Parse(parts[1]));
        return all.Where((_, i) => i % of == part - 1).ToArray();
    }
}

/// <summary>
/// Match after match, left at the worst moments: in the middle of its arrival, a Repossession, a shield, coins flying, its
/// end or the Payout. Nothing of it stays on the main menu or in the next match, nothing fails, and the game's objects
/// don't pile up. <c>CBC_SOAK=100</c> plays that many matches.
/// </summary>
[FullSuiteOnly("twelve matches left halfway")]
public class GildebloonSoakTest : GildebloonTest
{
    private static readonly string[] Moments = ["arrival", "Toll", "Repossession", "Tax Collectors", "beaten", "Payout"];

    protected override IEnumerator RunOn()
    {
        var matches = int.TryParse(System.Environment.GetEnvironmentVariable("CBC_SOAK"), out var asked) && asked > 0 ? asked : 12;
        var first = new Dictionary<string, int>();
        for (var i = 0; i < matches; i++)
        {
            var moment = Moments[i % Moments.Length];
            yield return Match(moment, i / Moments.Length % 2 == 1);
            AssertEquals((GildebloonBrain.Active, GildebloonSeizeLook.PadlockCount, GildebloonHud.Flying, GildebloonLook.Look != null, GildebloonLook.Ends.Count),
                (false, 0, 0, false, 0), $"Match {i + 1}, left at its {moment}: brain, padlocks, coins, look and ends on the main menu");
            AssertEquals(string.Join(", ", Left()), "", $"Match {i + 1}, left at its {moment}: objects left on the main menu");
            if (i % Moments.Length != Moments.Length - 1) continue;

            yield return Clean();
            var now = Counts();
            Log($"after {i + 1} matches: {string.Join(", ", now.Select(count => $"{count.Key} {count.Value}"))}, managed {GC.GetTotalMemory(true) / 1048576.0:0.0} MB, " +
                $"process {System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 / 1048576} MB");
            // the first dozen fills the caches
            if (i < 2 * Moments.Length) first = now;
            else
                foreach (var (key, value) in now)
                    Assert(value - first[key] <= (i + 1 - 2 * Moments.Length) * (key == "GameObject" ? 5 : 1) + 5, $"{key}s pile up: {first[key]} -> {value} after {i + 1} matches");
        }
        var boss = BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>();
        AssertEquals((HookErrors(boss, "OnTick"), HookErrors(boss, "OnUpdate")), (0, 0), "Failures in its hooks");
    }

    private IEnumerator Match(string moment, bool elite)
    {
        yield return SpawnGildebloon(80_000, elite);
        var boss = CurrentBoss;
        var match = InGame.instance.GetGameModel();
        if (moment != "arrival")
        {
            CreateTowerAt(InGame.instance.bridge, new Vector2(boss.Position.X + 25, boss.Position.Y + 30), match.GetTowerFromId("BananaFarm"), costOverride: 0);
            CreateTowerAt(InGame.instance.bridge, new Vector2(boss.Position.X + 45, boss.Position.Y - 25), match.GetTowerFromId("DartMonkey"), costOverride: 0);
            yield return WaitFor(() => GildebloonBrain.Stolen > 0 && GildebloonHud.Panel != null, "A Toll", 20);
        }
        if (moment is "arrival" or "Toll")
        {
            yield return new WaitForSecondsRealtime(0.3f);
            yield return ToMainMenu();
            yield break;
        }

        Hurt(boss, boss.bloonModel.maxHealth * 0.21f);
        yield return WaitForEachFrame(() => GildebloonHud.Banner != null, "The Repossession", 5);
        yield return new WaitForSecondsRealtime(moment == "Repossession" ? 0.3f : 1.5f);
        if (moment is "beaten" or "Payout")
        {
            yield return new WaitForSecondsRealtime(2);
            // no hit takes it past a skull: one after the other
            for (var start = Time.realtimeSinceStartup; GildebloonBrain.Active && Time.realtimeSinceStartup - start < 90;)
            {
                if (!boss.IsDestroyed) Hurt(boss, boss.bloonModel.maxHealth);
                yield return new WaitForSecondsRealtime(0.1f);
            }
            Assert(!GildebloonBrain.Active && GildebloonBrain.LastPayout > 0, "It is beaten and pays back");
            if (moment == "Payout") yield return new WaitForSecondsRealtime(2);
        }
        yield return ToMainMenu();
    }

    private static List<string> Left() =>
        Resources.FindObjectsOfTypeAll<GameObject>().Where(made => made.scene.IsValid() && made.activeInHierarchy &&
            made.transform.parent?.name != "ModHelperResources" && (made.name.StartsWith(Gildebloon.Name) || made.name == "Repossession")).Select(made => $"{made.transform.parent?.name}/{made.name}").Distinct().ToList();

    private static IEnumerator Clean()
    {
        yield return new WaitForSecondsRealtime(0.5f);
        var unload = Resources.UnloadUnusedAssets();
        while (!unload.isDone) yield return null;
        for (var i = 0; i < 4; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Il2CppSystem.GC.Collect();
            yield return null;
        }
    }

    private static Dictionary<string, int> Counts() => new()
    {
        ["Mesh"] = Resources.FindObjectsOfTypeAll<Mesh>().Length, ["Material"] = Resources.FindObjectsOfTypeAll<Material>().Length,
        ["Texture2D"] = Resources.FindObjectsOfTypeAll<Texture2D>().Length, ["Sprite"] = Resources.FindObjectsOfTypeAll<Sprite>().Length,
        ["GameObject"] = Resources.FindObjectsOfTypeAll<GameObject>().Length
    };
}
