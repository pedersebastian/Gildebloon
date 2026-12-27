using System;
using System.Collections;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

/// <summary>
/// Gildebloon's own model from Bundles/gildebloon-body.gba.gz takes the place of its Bloonarius body, normal and Elite,
/// and its portraits come from Images/ (#25). With CBC_SCREENSHOTS set it takes a screenshot of each, and of each
/// damage state at a set health (#24).
/// </summary>
[FullSuiteOnly("hurts each tier's look down to no health")]
public class GildebloonLookTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        Assert(GildebloonBoss.PortraitFor("Gildebloon") != BTD_Mod_Helper.Api.Enums.VanillaSprites.GoldenBloonIcon,
            "Gildebloon's portrait is in the mod");
        Assert(GildebloonBoss.PortraitFor("GildebloonElite") != BTD_Mod_Helper.Api.Enums.VanillaSprites.GoldenBloonIcon,
            "Elite Gildebloon's portrait is in the mod");

        var options = new BossOptions {Tiers = 2, SpawnRounds = "40,41", TierBosses = "Gildebloon,GildebloonElite"};
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(WeakBossDcm(), options));
        var manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;
        foreach (var tier in new[] {1, 2})
        {
            manager.SpawnBoss(tier, false);
            yield return WaitFor(() => GildebloonLook.Look != null || GildebloonLook.Tinted, $"Tier {tier}'s look", 10);
            AssertEquals(GildebloonLook.Problem, null, "The bundle loads");
            Assert(!GildebloonLook.Tinted, $"Tier {tier} has its own model");
            var renderers = GildebloonLook.Look!.GetComponentsInChildren<Renderer>().Length;
            Log($"tier {tier}: {manager.CurrentBoss?.bloonModel.id} with {renderers} renderers");
            Assert(renderers > 10, "The model has its parts");
            yield return new WaitForSecondsRealtime(2);
            if (TakesScreenshots)
            {
                yield return Screenshot($"gildebloon-tier{tier}");
                // again once Spawn has played (3.5 s) and its eyes are open, going along the track
                yield return new WaitForSecondsRealtime(2.5f);
                yield return Screenshot($"gildebloon-tier{tier}-awake");

                // each damage state, at a set health, before anything can kill it (#24); then back to full health
                var hurt = manager.CurrentBoss!;
                foreach (var share in new[] {0.6f, 0.3f, 0.08f})
                {
                    hurt.health = (int) (hurt.bloonModel.maxHealth * share);
                    var state = GildebloonClipPlayer.BaseFor(share);
                    // past a skull it plays Repossession (and Elite more after it): shoot the state once they are
                    // over and the body has blended back to it, or after 20 s with whatever plays then
                    yield return new WaitForSecondsRealtime(0.5f);
                    var waited = Time.realtimeSinceStartup;
                    var still = 0f;
                    while (still < 0.5f && Time.realtimeSinceStartup - waited < 20)
                    {
                        still = GildebloonLook.CurrentAnimation == null ? still + Time.unscaledDeltaTime : 0;
                        yield return null;
                    }

                    AssertEquals(GildebloonLook.BaseAnimation, state, $"Tier {tier} at {share:P0} health");
                    Log($"tier {tier}: {state} shot with {GildebloonLook.CurrentAnimation ?? "nothing"} over it");
                    yield return Screenshot($"gildebloon-tier{tier}-{state.ToLowerInvariant()}");
                }

                hurt.health = hurt.bloonModel.maxHealth;
                yield return new WaitForSecondsRealtime(0.5f);
            }

            // Hurt, the game swaps the body's parts (Elite's damage states); the Bloonarius body may show for a moment
            // until the next check, but never longer
            if (tier == 2)
            {
                PlaceStrongTower(InGame.instance.GetGameModel().GetTowerFromId("DartMonkey"));
                var boss = manager.CurrentBoss!;
                var run = 0;
                var longest = 0;
                var start = Time.realtimeSinceStartup;
                while (!boss.IsDestroyed && boss.health > boss.bloonModel.maxHealth * 0.1f && Time.realtimeSinceStartup - start < 60)
                {
                    run = GildebloonLook.BodyShows(boss) ? run + 1 : 0;
                    longest = Math.Max(longest, run);
                    yield return null;
                }
                Log($"tier {tier}: hurt to {boss.health}, body shown again {GildebloonLook.BodyShownAgain} times, at most {longest} frames");
                Assert(longest <= 1, $"The Bloonarius body showed for {longest} frames in a row");
            }

            manager.CurrentBoss?.Destroy();
            yield return new WaitForSecondsRealtime(1);
        }

        yield return ToMainMenu();
    }
}

/// <summary>
/// No sign of Bloonarius in a Gildebloon match (#25): not its slime on the map (a pile of money instead), not its body
/// as the Elite is beaten down past every skull and dies, not its skin on the Tax Collectors. In Advanced Mode the
/// map's effects follow the boss: a game boss's come back after Gildebloon's pile.
/// </summary>
[FullSuiteOnly("plays two games scanning every renderer for Bloonarius")]
public class GildebloonNoBloonariusTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Elite = true, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        yield return WaitFor(() => GildebloonMapLook.Pile != null, "The pile of money on the map", 10);
        // The gold takes the place of the game's effect round the map, so it follows the Ambient Map Effects setting (BTD6 58.0)
        var ambient = BossScreen.AmbientMapEffectsEnabled;
        Log($"ambient map effects {(ambient ? "on" : "off")}");
        if (ambient)
        {
            Assert(GildebloonMapOoze.Shown != null, "The gold round the map is there");
            Log($"gold round the map over {GildebloonMapOoze.Area.size}");
        }
        else Assert(GildebloonMapOoze.Shown == null, "No gold round the map with ambient map effects off");
        Assert(GildebloonMapLook.Modelled, "The pile is the one modelled in Blender (gildebloon-pile.mesh.gz)");
        Assert(Visuals.BossPresentation.MapEffects.All(name => !name.Contains("Bloonarius") ||
                UnityEngine.GameObject.Find(name) == null), $"Bloonarius's map effects are hidden: {string.Join(", ", Visuals.BossPresentation.MapEffects)}");
        AssertNoBloonarius("before the boss");
        yield return Screenshot("gildebloon-pile");

        var manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;
        manager.SpawnBoss(1, false);
        yield return WaitFor(() => GildebloonLook.Look != null, "The look", 10);
        var boss = manager.CurrentBoss!;

        // A tower that beats it in some 25 hits, so it goes through every skull and damage state
        var tower = InGame.instance.GetGameModel().GetTowerFromId("DartMonkey");
        MakeStrong(tower);
        foreach (var attack in tower.GetAttackModels())
        {
            foreach (var weapon in attack.weapons)
            {
                weapon.rate = 0.05f;
                if (weapon.projectile.GetDamageModel() is { } damage) damage.damage = boss.bloonModel.maxHealth / 25f;
            }
        }
        CreateTowerAt(InGame.instance.bridge, Vector2.zero, tower, costOverride: 0);
        InGame.instance.bridge.SetFastForward(true);

        var frames = 0;
        var collectors = 0;
        var start = Time.realtimeSinceStartup;
        var shotHurt = false;
        var shotCollector = false;
        var collectorLooks = 0;
        var seen = new System.Collections.Generic.Dictionary<IntPtr, int>();
        while (!boss.IsDestroyed && boss.health > 0)
        {
            if (Time.realtimeSinceStartup - start > 150) Fail($"Not beaten after 150s, {boss.health} health left");
            frames++;
            Assert(!GildebloonLook.BodyShows(boss), $"The Bloonarius body shows at {boss.health} health");
            foreach (var bloon in InGame.instance.GetBloons().Where(bloon => Gildebloon.IsCollector(bloon.bloonModel.id)))
            {
                collectors = Math.Max(collectors, 1);
                // The look takes the skin off the frame after the game sends it
                seen.TryGetValue(bloon.Pointer, out var seenFrames);
                seen[bloon.Pointer] = ++seenFrames;
                if (seenFrames < 3) continue;
                if (GildebloonLook.HasLook(bloon)) Assert(!GildebloonLook.BodyShows(bloon), "A Tax Collector's MOAB body doesn't show");
                Assert(bloon.mutators == null || !bloon.mutators.ToArray().Any(m => m.mutator?.id == GildebloonLook.BossSkinMutator),
                    "A Tax Collector has no boss skin");
            }
            if (frames % 5 == 0) AssertNoBloonarius($"at {boss.health} health");
            collectorLooks = Math.Max(collectorLooks, GildebloonLook.CollectorLooks);
            if (!shotCollector && GildebloonLook.CollectorLooks > 0 && TakesScreenshots)
            {
                shotCollector = true;
                yield return Screenshot("gildebloon-collector");
                // and once it has come out of the boss and gone ahead
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Screenshot("gildebloon-collector-out");
            }
            if (!shotHurt && boss.health < boss.bloonModel.maxHealth * 0.3f && TakesScreenshots)
            {
                shotHurt = true;
                yield return Screenshot("gildebloon-elite-hurt");
            }
            yield return null;
        }

        Log($"beaten after {frames} frames; skulls {InGame.instance.bridge.GetCurrentBossSkull()}, body parts hidden again {GildebloonLook.BodyShownAgain}, " +
            $"collectors seen {collectors}, collector looks now {GildebloonLook.CollectorLooks}");
        Assert(collectors > 0, "It sent Tax Collectors");
        Assert(collectorLooks > 0, "A Tax Collector had its own look");

        // Its end: it bursts into coins, and nothing of Bloonarius's death shows
        var end = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - end < 4)
        {
            AssertNoBloonarius("as it dies");
            yield return null;
        }
        Assert(GildebloonLook.BurstCount > 0, "It burst into coins");
        yield return ToMainMenu();

        // Advanced Mode: Lych's effects, then Gildebloon's pile, then Lych's again
        options = new BossOptions {Tiers = 3, SpawnRounds = "40,41,42", TierBosses = "Lych,Gildebloon,Lych"};
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(WeakBossDcm(), options));
        manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;
        foreach (var tier in new[] {1, 2, 3})
        {
            manager.SpawnBoss(tier, false);
            yield return new WaitForSecondsRealtime(1.5f);
            var effects = string.Join(", ", Visuals.BossPresentation.MapEffects);
            var active = Visuals.BossPresentation.MapEffects.Count(name => UnityEngine.GameObject.Find(name) != null);
            Log($"tier {tier}: effects {effects} ({active} shown), pile {GildebloonMapLook.Pile != null}");
            if (tier == 2)
            {
                AssertNotNull(GildebloonMapLook.Pile, "Gildebloon's pile");
                Assert((GildebloonMapOoze.Shown != null) == BossScreen.AmbientMapEffectsEnabled,
                    "Gildebloon's glow round the map, with ambient map effects on");
                AssertNoBloonarius("at Gildebloon's tier");
            }
            else
            {
                Assert(GildebloonMapLook.Pile == null, $"No pile at tier {tier}");
                Assert(GildebloonMapOoze.Shown == null, $"No Gildebloon glow round the map at tier {tier}, a game boss's");
                Assert(effects.Length == 0 || active > 0, $"Lych's effects show at tier {tier}");
            }
            manager.CurrentBoss?.Destroy();
            yield return new WaitForSecondsRealtime(1);
        }
        yield return ToMainMenu();
    }

    private void AssertNoBloonarius(string when)
    {
        var showing = GildebloonLook.BloonariusShowing();
        Assert(showing.Count == 0, $"Bloonarius shows {when}: {string.Join(", ", showing.Take(5))}");
    }
}

/// <summary>
/// What towers put on a boss shows on Gildebloon (#25): the game draws it in Bloonarius's overlays (Gildebloon's
/// overlay class is Bloonarius's), which the look used to hide with Bloonarius's body. A Ninja's sticky bomb shows,
/// on Bloonarius's rig shrunk onto Gildebloon; a Glue Gunner's green glue and a Wizard's fire show as Gildebloon's
/// own coats in place of the game's, which are shaped for Bloonarius, and so does a Dartling's Laser Shock. Tax
/// Collectors are spawned for a look at their size.
/// </summary>
[FullSuiteOnly("plays a game until glue, fire, laser shock and a sticky bomb are on it")]
public class GildebloonOverlayTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 20000;
        dcm.bloonModifiers.healthMultipliers.boss = 30;
        dcm.bloonModifiers.bossSpeedMultiplier = 0.2f;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        Assert(GildebloonBody.Ready, "The modelled body loaded");

        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        yield return UntilBossArrives();
        // Tax Collectors are as big as the MOAB or BFB they replace: a look at them before the towers come, without the
        // round's own MOAB in the way
        foreach (var other in InGame.instance.GetBloons().Where(bloon => !bloon.bloonModel.isBoss).ToList()) other.Destroy();
        InGame.instance.SpawnBloons(Gildebloon.CollectorId, 1, 0);
        InGame.instance.SpawnBloons(Gildebloon.BfbCollectorId, 1, 0);
        // It takes a tenth of a second. Once in many runs (2026-12-26, in a window) they never came: this tells what was there
        for (var wait = 0f; wait < 5 && GildebloonLook.CollectorLooks < 2; wait += Time.unscaledDeltaTime) yield return null;
        if (GildebloonLook.CollectorLooks < 2)
        {
            Log($"looks {GildebloonLook.CollectorLooks}, time scale {Time.timeScale}, bloons: " + string.Join(", ", InGame.instance.GetBloons().Select(bloon =>
                $"{bloon.bloonModel.id} at {bloon.distanceTraveled:0}{(bloon.IsDestroyed ? " destroyed" : "")}{(bloon.GetUnityDisplayNode() == null ? " without a display" : "")}{(GildebloonLook.HasLook(bloon) ? " with a look" : "")}")));
        }
        yield return WaitFor(() => GildebloonLook.CollectorLooks >= 2, "Two Tax Collectors with their look", 10);
        for (var wait = 0f; wait < 4; wait += Time.unscaledDeltaTime)
        {
            foreach (var other in InGame.instance.GetBloons().Where(bloon => !bloon.bloonModel.isBoss && !Gildebloon.IsCollector(bloon.bloonModel.id)).ToList())
                other.Destroy();
            yield return null;
        }
        yield return Screenshot("gildebloon-collectors-sized");

        var position = manager.CurrentBoss!.Position;
        CreateTowerAt(bridge, new Vector2(position.X + 22, position.Y + 22), InGame.instance.GetGameModel().GetTowerFromId("GlueGunner-300"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X - 22, position.Y + 22), InGame.instance.GetGameModel().GetTowerFromId("NinjaMonkey-004"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X, position.Y - 28), InGame.instance.GetGameModel().GetTowerFromId("WizardMonkey-030"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X + 30, position.Y - 10), InGame.instance.GetGameModel().GetTowerFromId("DartlingGunner-200"), costOverride: 0);

        Transform? Overlay(string name)
        {
            var display = manager.CurrentBoss?.GetUnityDisplayNode();
            return display == null ? null
                : display.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name && t.parent?.name == GildebloonLook.OverlaysName);
        }

        // A sticky bomb is the game's own, drawn on it
        yield return WaitFor(() => Overlay("BloonariusStickyBomb")?.gameObject.activeInHierarchy == true, "A sticky bomb on Gildebloon", 40);
        var bomb = Overlay("BloonariusStickyBomb")!.GetComponentsInChildren<Renderer>().ToList();
        Assert(bomb.Count > 0 && bomb.All(r => !r.forceRenderingOff), "The sticky bomb is drawn on Gildebloon");

        // Glue and fire coat the whole boss: Gildebloon's own coat shows, the game's (Bloonarius-shaped) doesn't
        foreach (var (name, coat) in new[] {("BloonariusGlueDissolve", "GlueDissolve"), ("BloonariusFire", "Fire"), ("BloonariusLaserShockEffect", "LaserShock")})
        {
            yield return WaitFor(() => Overlay(name)?.gameObject.activeInHierarchy == true && GildebloonLook.CoatsShown.Contains(coat),
                $"{coat} on Gildebloon", 40);
            // The look hides the game's coat when it comes on and then every few frames, so parts the game adds a moment
            // later are hidden at the next look
            yield return WaitFor(() => Overlay(name)?.GetComponentsInChildren<Renderer>().All(r => r.forceRenderingOff) == true,
                $"The game's {name} is hidden", 2);
        }
        Log($"coats shown: {string.Join(", ", GildebloonLook.CoatsShown)}");

        // On its body: the overlays' rig is shrunk onto it
        var rig = Overlay("BloonariusGlueDissolve")!.parent.parent;
        AssertEquals(rig.localScale, GildebloonLook.OverlayScale, "Bloonarius's rig shrunk onto Gildebloon");
        Assert(GildebloonLook.OverlaysOn >= 2, $"Effects on it: {GildebloonLook.OverlaysOn}");
        yield return Screenshot("gildebloon-overlays");
        yield return ToMainMenu();
    }
}

/// <summary>
/// The coats GildebloonOverlayTest doesn't put on it (#25): plain glue, the pink glue with bubbles and Unstable
/// Concoction's acid. Each tower in a game of its own: while
/// the game's overlay is on, Gildebloon's own coat shows and the game's (shaped for Bloonarius) doesn't draw. The game
/// switches its overlays to what is on the boss every frame, so it takes the real towers.
/// </summary>
[FullSuiteOnly("plays three games, a tower's coat in each")]
public class GildebloonCoatsTest : GildebloonTest
{
    private static readonly (string Tower, string Overlay, string Coat)[] Steps =
    [
        ("GlueGunner-200", "BloonariusGlueBasic", "GlueBasic"),
        // On a boss the pink glue with bubbles comes from 2-0-5; 0-0-4 and 0-0-5 glue no boss. Plain pink glue
        // (GlueStronger) is 2-0-3's and 2-0-4's in the models, but neither glued it in 25 s (2026-11-22), so it isn't here
        ("GlueGunner-205", "BloonariusGlueStrongerDot", "GlueStrongerDot"),
        ("Alchemist-030", "BloonariusUnstableConcoction", "UnstableConcoction")
    ];

    protected override IEnumerator RunOn()
    {
        // a game each: a glued bloon isn't glued again by another Glue Gunner
        var failed = new System.Collections.Generic.List<string>();
        foreach (var (tower, overlay, coat) in Steps)
        {
            var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
            var dcm = WeakBossDcm();
            dcm.startRules.cash = 20000;
            dcm.bloonModifiers.healthMultipliers.boss = 30;
            dcm.bloonModifiers.bossSpeedMultiplier = 0.2f;
            yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
            Assert(GildebloonBody.Ready, "The modelled body loaded");
            var bridge = InGame.instance.bridge;
            var manager = bridge.Simulation.map.spawner.bossBloonManager;
            yield return UntilBossArrives();
            yield return new WaitForSecondsRealtime(1);

            Transform? Overlay(string name)
            {
                var display = manager.CurrentBoss?.GetUnityDisplayNode();
                return display == null ? null
                    : display.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name && t.parent?.name == GildebloonLook.OverlaysName);
            }

            AssertEquals(GildebloonLook.CoatsShown.Count, 0, "No coat without an effect on it");
            var position = manager.CurrentBoss!.Position;
            CreateTowerAt(bridge, new Vector2(position.X + 22, position.Y + 22), InGame.instance.GetGameModel().GetTowerFromId(tower), costOverride: 0);
            var seen = new System.Collections.Generic.HashSet<string>();
            for (var waited = 0f; waited < 25 && !(Overlay(overlay)?.gameObject.activeInHierarchy == true && GildebloonLook.CoatsShown.Contains(coat));
                 waited += Time.unscaledDeltaTime)
            {
                var group = Overlay(overlay)?.parent;
                for (var i = 0; group != null && i < group.childCount; i++)
                {
                    if (group.GetChild(i).gameObject.activeSelf && seen.Add(group.GetChild(i).name)) Log($"{tower}: on {group.GetChild(i).name}");
                }
                yield return null;
            }
            if (!(Overlay(overlay)?.gameObject.activeInHierarchy == true && GildebloonLook.CoatsShown.Contains(coat)))
                failed.Add($"{coat} from a {tower}; on: {string.Join(", ", seen)}");
            else if (!Overlay(overlay)!.GetComponentsInChildren<Renderer>().All(r => r.forceRenderingOff)) failed.Add($"The game's {overlay} draws");
            Log($"{tower}: coats shown {string.Join(", ", GildebloonLook.CoatsShown)}");
            yield return ToMainMenu();
        }
        AssertEquals(string.Join("; ", failed), "", "Every coat showed");
    }
}

/// <summary>
/// Tax Collectors are as big as the bloon they replace (#25): each kind's look covers that bloon's length and width
/// (measured from the game's MOAB, BFB and ZOMG), within a tenth, and the bloon's own body doesn't draw
/// </summary>
public class GildebloonCollectorSizeTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        Assert(GildebloonBody.Ready, "The modelled body loaded");

        foreach (var kind in Gildebloon.CollectorKinds)
        {
            InGame.instance.SpawnBloons(kind.Id, 1, 0);
            Il2CppAssets.Scripts.Simulation.Bloons.Bloon? collector = null;
            yield return WaitFor(() =>
            {
                collector = InGame.instance.GetBloons().FirstOrDefault(bloon => bloon.bloonModel.id == kind.Id);
                return collector != null && GildebloonLook.HasLook(collector);
            }, $"A {kind.Source} Tax Collector with its look", 5);
            yield return null;
            var found = collector!;

            var node = found.GetUnityDisplayNode().transform;
            var look = node.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith(GildebloonLook.RootName) && t.parent == node);
            var points = look.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh != null).SelectMany(f =>
                new[] {-1, 1}.SelectMany(x => new[] {-1, 1}.SelectMany(y => new[] {-1, 1}.Select(z =>
                    node.InverseTransformPoint(f.transform.TransformPoint(f.sharedMesh.bounds.center +
                                                                          Vector3.Scale(f.sharedMesh.bounds.extents, new Vector3(x, y, z)))))))).ToList();
            var width = points.Max(p => p.x) - points.Min(p => p.x);
            var length = points.Max(p => p.z) - points.Min(p => p.z);
            Log($"{kind.Id}: {width:0.0} x {length:0.0}, its bloon {kind.Width} x {kind.Length}");
            Assert(System.Math.Abs(length - kind.Length) <= kind.Length * 0.1f, $"{kind.Id} is as long as a {kind.Source}: {length:0.0} of {kind.Length}");
            Assert(System.Math.Abs(width - kind.Width) <= kind.Width * 0.1f, $"{kind.Id} is as wide as a {kind.Source}: {width:0.0} of {kind.Width}");
            Assert(!GildebloonLook.BodyShows(found), $"The {kind.Source}'s own body doesn't draw");
            found.Destroy();
            yield return null;
        }
        yield return ToMainMenu();
    }
}

/// <summary>
/// The game gives Gildebloon's display to the next boss made from Bloonarius: tier 6 is made from tier 5, so a Bloonarius
/// there gets it with its rig, which Gildebloon shrinks for towers' effects, at its own size, and with its body drawn (#42)
/// </summary>
[FullSuiteOnly("watches a Bloonarius for 10 s: it shrank only after a few")]
public class GildebloonSharedDisplayTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var dcm = WeakBossDcm();
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        dcm.bloonModifiers.bossSpeedMultiplier = 0.2f;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions
        {
            Tiers = 7, SpawnRounds = "40,41,42,43,44,45,46",
            TierBosses = "Gildebloon,Bloonarius,Gildebloon,Gildebloon,Gildebloon,Bloonarius,Gildebloon"
        }));
        var manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;

        manager.SpawnBoss(5, false);
        yield return WaitFor(() => GildebloonLook.Look != null && Rig() is { } shrunk && shrunk.localScale == GildebloonLook.OverlayScale,
            "Gildebloon with the rig shrunk", 10);
        yield return new WaitForSecondsRealtime(2);
        var display = manager.CurrentBoss!.GetUnityDisplayNode().Pointer;
        manager.CurrentBoss.Destroy();
        yield return new WaitForSecondsRealtime(1);

        manager.SpawnBoss(6, false);
        yield return WaitFor(() => Rig() != null, "Bloonarius", 10);
        var boss = manager.CurrentBoss!;
        AssertEquals(boss.GetUnityDisplayNode().Pointer, display, "Bloonarius has the display Gildebloon had");
        var start = Time.realtimeSinceStartup;
        var last = Vector3.zero;
        var wrong = 0;
        while (Time.realtimeSinceStartup - start < 10)
        {
            var rig = Rig()!;
            if (rig.localScale != last)
            {
                last = rig.localScale;
                var animator = boss.GetUnityDisplayNode().GetComponentInChildren<Animator>();
                var state = animator != null && animator.GetCurrentAnimatorClipInfo(0) is {Length: > 0} info ? info[0].clip.name : "none";
                Log($"after {Time.realtimeSinceStartup - start:0.0} s: rig {last.ToString("F2")} at {rig.localPosition.ToString("F2")}, playing {state}");
            }
            if (Vector3.Distance(rig.localScale, Vector3.one) > 0.05f) wrong++;
            yield return null;
        }
        AssertEquals(wrong, 0, "Frames with Bloonarius's rig at another size than its own");
        Assert(GildebloonLook.BodyShows(boss), "Bloonarius's body is drawn");
        yield return Screenshot("gildebloon-bloonarius-after");
        yield return ToMainMenu();

        Transform? Rig()
        {
            var node = manager.CurrentBoss?.GetUnityDisplayNode();
            return node == null ? null
                : node.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == GildebloonLook.OverlaysName)?.parent;
        }
    }
}

/// <summary>
/// What Gildebloon puts on the map keeps up with changes: the gold outline of a seized Banana Farm that is upgraded, which
/// gives it a new display (#45), and the glow round the screen when the window gets another shape (#50)
/// </summary>
[FullSuiteOnly("waits until a seized farm is free again")]
public class GildebloonMapChangesTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var dcm = WeakBossDcm();
        dcm.bloonModifiers.healthMultipliers.boss = 30;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"}));
        var bridge = InGame.instance.bridge;
        var towers = bridge.Simulation.towerManager;

        // Put up by the test when the player has ambient map effects off, so their setting is left alone
        yield return WaitFor(() => GildebloonMapLook.Showing, "Gildebloon's effects on the map", 10);
        var camera = Camera.main!;
        if (!BossScreen.AmbientMapEffectsEnabled) GildebloonMapOoze.Show(camera, BossScreen.MapRoot()!);
        yield return WaitFor(() => GildebloonMapOoze.Shown != null, "The glow round the screen", 10);
        var (scale, aspect) = (GildebloonMapOoze.Shown!.transform.localScale, camera.aspect);
        camera.aspect = aspect * 0.6f;
        yield return null;
        yield return null;
        Assert(Math.Abs(camera.aspect - aspect * 0.6f) < 0.001f, $"The camera has the window's new shape: {camera.aspect}");
        var narrow = GildebloonMapOoze.Shown!.transform.localScale;
        Log($"glow {scale.ToString("F2")} -> {narrow.ToString("F2")} over {GildebloonMapOoze.Area.size}");
        Assert(Math.Abs(narrow.x - scale.x * 0.6f) < 0.01f * scale.x && Math.Abs(narrow.z - scale.z) < 0.01f * scale.z,
            $"The glow is as wide as the view: {scale} -> {narrow}");
        camera.ResetAspect();
        yield return null;
        yield return null;
        Assert(Vector3.Distance(GildebloonMapOoze.Shown!.transform.localScale, scale) < 0.01f * scale.x, "And back again");
        yield return Screenshot("gildebloon-glow");
        if (!BossScreen.AmbientMapEffectsEnabled) GildebloonMapOoze.Hide();

        yield return UntilBossArrives();
        var boss = bridge.Simulation.map.spawner.bossBloonManager.CurrentBoss!;
        var match = InGame.instance.GetGameModel();
        CreateTowerAt(bridge, new Vector2(boss.Position.X + 25, boss.Position.Y + 30), match.GetTowerFromId("BananaFarm"), costOverride: 0);
        yield return WaitFor(() => towers.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList().Count > 0, "The farm", 10);
        var farm = towers.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList()[0];
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => GildebloonBrain.SeizedCount > 0, "The farm seized", 5);
        yield return WaitFor(() => Outlined() > 0, "The seized farm's outline", 2);
        var first = farm.GetUnityDisplayNode().Pointer;

        farm.UpdateRootModel(match.GetTowerFromId("BananaFarm-300"));
        yield return WaitFor(() => farm.GetUnityDisplayNode() is { } node && node.Pointer != first, "The upgraded farm's display", 5);
        yield return WaitFor(() => Outlined() > 0, "The upgraded farm's outline", 2);
        AssertEquals(GildebloonBrain.SeizedCount, 1, "It is still seized");
        yield return Screenshot("gildebloon-upgraded-farm");

        yield return WaitFor(() => GildebloonBrain.SeizedCount == 0, "The farm going free", GildebloonBrain.SeizeSeconds + 5);
        yield return new WaitForSecondsRealtime(0.2f);
        AssertEquals(Outlined(), 0, "Renderers with the outline once it is free");
        yield return ToMainMenu();

        int Outlined() => farm.GetUnityDisplayNode() is not { } node ? 0 : node.GetComponentsInChildren<Renderer>().Count(renderer =>
        {
            if (!renderer.HasPropertyBlock()) return false;
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            var colour = block.GetColor("_OutlineColor");
            return colour.r > 0.9f && colour.g is > 0.7f and < 0.85f;
        });
    }
}
