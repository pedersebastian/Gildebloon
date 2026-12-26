using System;
using System.Collections;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

/// <summary>
/// Its animations follow the game's speed: Spawn lasts as long by the game's clock on fast forward as at normal speed
/// (#38). And damage too small to see in one frame still makes it flinch (#43)
/// </summary>
public class GildebloonAnimationTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var dcm = WeakBossDcm();
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions {Boss = Gildebloon.Boss, Tiers = 2, SpawnRounds = "40,41"}));
        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        Assert(GildebloonBody.Ready, "The modelled body loaded");
        // Its length in the body's file
        const float spawn = 3.5f;
        foreach (var fast in new[] {false, true})
        {
            bridge.SetFastForward(fast);
            manager.SpawnBoss(fast ? 2 : 1, false);
            yield return WaitForEachFrame(() => GildebloonLook.CurrentAnimation == "Spawn", "Spawn", 10);
            var start = Time.time;
            var frame = 0f;
            while (GildebloonLook.CurrentAnimation == "Spawn")
            {
                if (Time.time - start > 10) Fail("Spawn didn't end");
                frame = Math.Max(frame, Time.deltaTime);
                yield return null;
            }
            var lasted = Time.time - start;
            Log($"Spawn at speed {Time.timeScale}: {lasted:0.00} s of game time, longest frame {frame:0.00}");
            Assert(!fast || Time.timeScale > 1, "It is on fast forward");
            Assert(Math.Abs(lasted - spawn) <= 0.1f + 2 * frame, $"Spawn lasts {spawn} s at speed {Time.timeScale}, not {lasted:0.00}");
            bridge.SetFastForward(false);
            if (fast) break;

            // 9 % of its health, 0.15 % a frame: before the first skull
            var boss = manager.CurrentBoss!;
            var hits = 0;
            for (var i = 0; i < 60; i++)
            {
                boss.health -= (int) (boss.bloonModel.maxHealth * 0.0015f);
                yield return null;
                if (GildebloonLook.CurrentAnimation == "Hit") hits++;
            }
            Log($"Steady damage: Hit for {hits} of 60 frames");
            Assert(hits > 0, "Steady damage makes it flinch");
            boss.Destroy();
            yield return new WaitForSecondsRealtime(1);
        }
        yield return ToMainMenu();
    }
}

/// <summary>
/// Its ends play on the map, where it was last seen, and not where the game puts a gone bloon's display (#51): a Tax
/// Collector's burst with its coins (#41), Death and Payout when it is beaten, Escape when it leaks and the match is over
/// </summary>
public class GildebloonEndTest : GildebloonTest
{
    /// <summary>How far from where it was last seen an end may be: a frame or two of moving</summary>
    private const float Near = 25;

    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 2, SpawnRounds = "40,41"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 100_000;
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        var manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;

        // A Tax Collector
        InGame.instance.SpawnBloons(Gildebloon.CollectorKinds[0].Id, 1, 0);
        yield return WaitFor(() => GildebloonLook.CollectorLooks > 0, "The Tax Collector's look", 10);
        yield return new WaitForSecondsRealtime(1);
        var collector = InGame.instance.GetBloons().First(bloon => Gildebloon.IsCollector(bloon.bloonModel.id));
        var at = collector.GetUnityDisplayNode()!.transform.position;
        collector.Destroy();
        yield return WaitForEachFrame(() => GildebloonLook.Ends.Count > 0, "The Tax Collector's burst", 3);
        var first = GildebloonLook.Ends[0];
        yield return new WaitForSecondsRealtime(0.4f);
        var later = GildebloonLook.Ends[0];
        Log($"Tax Collector last at {at}, bursts at {first.Position}, {first.Coins} coins, part {first.PartScale:0.00} -> {later.PartScale:0.00}");
        Assert(Vector3.Distance(at, first.Position) < Near, $"It bursts where it was: {first.Position}, it was at {at}");
        Assert(first.Coins > 0, "Coins fly from it");
        Assert(later.PartScale < first.PartScale * 0.8f, "Its parts shrink away");
        yield return Screenshot("gildebloon-collector-end");
        yield return WaitFor(() => GildebloonLook.Ends.Count == 0, "The burst being taken away", 5);

        // Beaten by a tower
        manager.SpawnBoss(1, false);
        yield return WaitFor(() => manager.CurrentBoss != null && GildebloonLook.Look != null, "Tier 1's look", 10);
        yield return new WaitForSecondsRealtime(3);
        var boss = manager.CurrentBoss!;
        var tower = InGame.instance.GetGameModel().GetTowerFromId("DartMonkey");
        MakeStrong(tower);
        CreateTowerAt(InGame.instance.bridge, Vector2.zero, tower, costOverride: 0);
        yield return WaitForEachFrame(() =>
        {
            // once it is beaten the game has moved its display off the map
            if (boss.IsDestroyed || boss.health <= 0) return true;
            if (GildebloonLook.Look != null) at = GildebloonLook.Look.transform.position;
            return false;
        }, "Gildebloon beaten", 60);
        yield return CheckEnd("Death", at);
        yield return new WaitForSecondsRealtime(0.8f);
        yield return Screenshot("gildebloon-death");
        yield return WaitFor(() => GildebloonLook.Ends.Any(end => end.Animation == "Payout"), "The Payout after Death", 8);
        yield return CheckEnd("Payout", at);
        yield return WaitFor(() => GildebloonLook.Ends.All(end => end.Animation == null), "The Payout being taken away", 8);

        // Leaked: the match is over and the game's time stands still, but it still gets away
        foreach (var strong in InGame.instance.bridge.Simulation.towerManager.GetTowers().ToList()) strong.Destroy();
        manager.SpawnBoss(2, false);
        yield return WaitFor(() => manager.CurrentBoss != null && GildebloonLook.Look != null, "Tier 2's look", 10);
        yield return new WaitForSecondsRealtime(1);
        boss = manager.CurrentBoss!;
        var path = boss.path;
        var arrived = at = GildebloonLook.Look!.transform.position;
        // It leaks some 160 before the path's end here (measured 2026-12-22). Its display follows a jump only when the
        // simulation has run a little, so it goes the last bit in small steps.
        boss.SetPath(path, path.Length - 200, true);
        yield return new WaitForSecondsRealtime(1);
        for (var step = 0; step < 100 && !boss.IsDestroyed; step++)
        {
            boss.SetPath(path, boss.DistanceTraveled + 2, true);
            var wait = Time.realtimeSinceStartup;
            while (!boss.IsDestroyed && Time.realtimeSinceStartup - wait < 0.05f)
            {
                if (GildebloonLook.Look != null) at = GildebloonLook.Look.transform.position;
                yield return null;
            }
        }
        Assert(boss.IsDestroyed, "It leaked");
        Assert(Vector3.Distance(arrived, at) > 2 * Near, $"Its look came along to the exit: {arrived} -> {at}");
        yield return CheckEnd("Escape", at);
        AssertEquals(Time.timeScale, 0f, "The match is over");
        yield return new WaitForSecondsRealtime(0.8f);
        yield return Screenshot("gildebloon-escape");
        yield return WaitFor(() => GildebloonLook.Ends.Count == 0, "Escape playing to its end", 6);
        yield return ToMainMenu();
    }

    private IEnumerator CheckEnd(string animation, Vector3 at)
    {
        yield return WaitForEachFrame(() => GildebloonLook.Ends.Any(end => end.Animation == animation), animation, 3);
        var position = GildebloonLook.Ends.First(end => end.Animation == animation).Position;
        Log($"{animation} at {position}, last seen at {at}");
        Assert(Vector3.Distance(at, position) < Near, $"{animation} plays where it was: {position}, it was at {at}");
    }
}

/// <summary>
/// A restart takes its end away and starts none: with Gildebloon on the map, and while it still gets away after a leak.
/// Now that the ends are on the map (#51) one left over would be seen in the new match
/// </summary>
public class GildebloonEndRestartTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var dcm = WeakBossDcm();
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"}));
        var left = new System.Collections.Generic.List<string>();
        foreach (var leaked in new[] {false, true})
        {
            var manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;
            manager.SpawnBoss(1, false);
            yield return WaitFor(() => manager.CurrentBoss != null && GildebloonLook.Look != null, "Its look", 10);
            yield return new WaitForSecondsRealtime(1);
            if (leaked)
            {
                manager.CurrentBoss!.Leaked();
                yield return WaitForEachFrame(() => GildebloonLook.Ends.Any(end => end.Animation == "Escape"), "Escape", 3);
            }

            InGame.instance.RunRestart();
            var most = 0;
            var last = 0;
            var start = Time.realtimeSinceStartup;
            // The frame of the restart itself may still have the old one
            yield return null;
            while (Time.realtimeSinceStartup - start < 3)
            {
                yield return null;
                last = GildebloonLook.Ends.Count;
                most = System.Math.Max(most, last);
            }
            Log($"Restart, leaked {leaked}: at most {most} ends after it, {last} after 3 s");
            if (most > 0) left.Add($"leaked {leaked}: {most}");
        }
        AssertEquals(left.Count, 0, $"No end plays after a restart ({string.Join("; ", left)})");
        yield return ToMainMenu();
    }
}

/// <summary>
/// The shield is seen (#40): at a skull VaultUp plays after Repossession, and its shell stays round Gildebloon until the
/// shield goes and VaultBreak shatters it. And its bar goes with the boss (#39): when it is taken away, when it leaks,
/// and after a restart
/// </summary>
[FullSuiteOnly("waits until a skull's shield is gone")]
public class GildebloonShieldLookTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 50_000;
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions {Boss = Gildebloon.Boss, Tiers = 3, SpawnRounds = "40,41,42"}));
        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;

        yield return Shielded(1);
        var boss = manager.CurrentBoss!;
        AssertEquals(GildebloonLook.ShellScale, 0f, "No shell yet during Repossession");
        yield return WaitForEachFrame(() => GildebloonLook.CurrentAnimation == "VaultUp", "VaultUp after Repossession", 8);
        yield return WaitForEachFrame(() => GildebloonLook.CurrentAnimation != "VaultUp", "VaultUp to its end", 4);
        yield return Screenshot("gildebloon-shell");
        var frames = 0;
        var least = 2f;
        while (GildebloonBrain.Armour(boss) > 0)
        {
            least = Math.Min(least, GildebloonLook.ShellScale);
            frames++;
            yield return null;
        }
        Log($"the shell was at least {least:0.00} of its size over {frames} frames");
        Assert(frames > 30 && least > 0.95f, $"The shell stays while the shield is up: {least} over {frames} frames");
        yield return WaitForEachFrame(() => GildebloonLook.LastAnimation == "VaultBreak", "VaultBreak as it goes", 2);
        yield return WaitForEachFrame(() => GildebloonLook.CurrentAnimation != "VaultBreak", "VaultBreak to its end", 4);
        yield return new WaitForSecondsRealtime(0.3f);
        AssertEquals(GildebloonLook.ShellScale, 0f, "The shell is gone with the shield");
        boss.Destroy();
        yield return new WaitForSecondsRealtime(1);

        // Taken away with the shield up
        yield return Shielded(2);
        manager.CurrentBoss!.Destroy();
        yield return new WaitForSecondsRealtime(0.5f);
        AssertEquals(GildebloonHud.ShieldShown, 0f, "The bar goes when the boss is taken away");

        // Leaked with it up, and a restart
        yield return Shielded(3);
        manager.CurrentBoss!.Leaked();
        yield return WaitForEachFrame(() => bridge.Simulation.GameOver, "The match being over", 5);
        yield return null;
        yield return null;
        AssertEquals(GildebloonHud.ShieldShown, 0f, "The bar goes when it leaks");
        InGame.instance.RunRestart();
        for (var start = Time.realtimeSinceStartup; Time.realtimeSinceStartup - start < 2;)
        {
            yield return null;
            if (GildebloonHud.ShieldShown > 0) Fail("The bar shows after a restart");
        }
        yield return ToMainMenu();

        // A tier with the shield of its first skull, and its bar
        IEnumerator Shielded(int tier)
        {
            manager.SpawnBoss(tier, false);
            yield return WaitFor(() => manager.CurrentBoss != null && GildebloonLook.Look != null, $"Tier {tier}'s look", 10);
            // Spawn (3.5 s) matters more than Repossession
            yield return WaitForEachFrame(() => GildebloonLook.CurrentAnimation != "Spawn", "Spawn to its end", 6);
            yield return new WaitForSecondsRealtime(0.5f);
            manager.CurrentBoss!.SetHealth((int) (manager.CurrentBoss.bloonModel.maxHealth * 0.79f));
            yield return WaitForEachFrame(() => GildebloonHud.ShieldShown > 0, $"Tier {tier}'s shield bar", 5);
        }
    }
}

/// <summary>
/// Tarnish shows (#25): an Alchemist's potions hitting Gildebloon make its modelled body play TarnishHit. The game's
/// damage can't be hooked, so the look counts a hit right after an acid projectile was at it.
/// </summary>
[FullSuiteOnly("plays a game until an Alchemist has hit it")]
public class GildebloonTarnishTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 20000;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        Assert(GildebloonBody.Ready, "The modelled body loaded");

        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        bridge.SetFastForward(true);
        bridge.StartRound();
        yield return WaitFor(() => manager.CurrentBoss != null, "Gildebloon arriving", 90);
        var before = GildebloonLook.TarnishHits;
        var position = manager.CurrentBoss!.Position;
        // Tarnish is the match's, not the game's (#11)
        Assert(Gildebloon.HasTarnish(InGame.instance.GetGameModel().GetTowerFromId("Alchemist")), "The match's Alchemist has Tarnish");
        CreateTowerAt(bridge, new Vector2(position.X + 20, position.Y + 25), InGame.instance.GetGameModel().GetTowerFromId("Alchemist"), costOverride: 0);
        var (boss, health) = (manager.CurrentBoss!, manager.CurrentBoss!.health);
        for (var start = Time.realtimeSinceStartup; GildebloonLook.TarnishHits == before && Time.realtimeSinceStartup - start < 40;) yield return null;
        // it didn't come once in a full run (2026-12-26) and did in ten runs after: what to look at if it happens again
        Assert(GildebloonLook.TarnishHits > before, $"An Alchemist's hit tarnishes it: health {health} -> {boss.health}, gone {boss.IsDestroyed}, " +
            $"at {boss.DistanceTraveled:0}, shield {GildebloonBrain.Armour(boss)}, the Alchemist dealt " +
            string.Join(", ", bridge.Simulation.towerManager.GetTowersByBaseId("Alchemist").ToList().Select(tower => tower.damageDealt)));
        Log($"tarnished {GildebloonLook.TarnishHits - before} times, last animation {GildebloonLook.LastAnimation}");
        yield return ToMainMenu();
    }
}
