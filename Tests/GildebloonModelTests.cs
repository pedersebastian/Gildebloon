using System;
using System.Collections;
using System.Linq;
using Il2CppAssets.Scripts.Data.Boss;
using Il2CppAssets.Scripts.Models.Bloons.Behaviors;
using Il2CppAssets.Scripts.Models.ServerEvents;
using Il2CppAssets.Scripts.Unity;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;

namespace GildebloonMod;

/// <summary>
/// Gildebloon's models: every tier, normal and Elite, with its health, speed, skulls and behaviours, and its Tax
/// Collectors
/// </summary>
public class GildebloonModelTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var game = Game.instance.model;
        AssertEquals(Gildebloon.Register(game), 0, "Registering again adds nothing");
        foreach (var elite in new[] {false, true})
        {
            for (var tier = 1; tier <= CbcApi.Tiers; tier++)
            {
                var id = BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>().ModelId(elite, tier);
                Assert(game.DoesBloonExist(id), $"{id} exists");
                var model = game.GetBloon(id);
                AssertEquals(model.maxHealth, (elite ? Gildebloon.EliteHealth : Gildebloon.Health)[tier - 1], $"{id} health");
                Assert(Math.Abs(model.speed - Gildebloon.Speed[tier - 1]) < 0.0001f, $"{id} speed {model.speed}");
                Assert(model.isBoss, $"{id} is a boss");
                AssertEquals(string.Join(" ", ModCustomBoss.SkullsOf(model) ?? []), string.Join(" ", elite ? Gildebloon.EliteSkulls : Gildebloon.Skulls), $"{id} skulls");
                AssertEquals(model.GetBehaviors<SpawnBloonsActionModel>().Count(spawn => !Gildebloon.IsCollector(spawn.bloonType)), 0,
                    $"{id} has none of Bloonarius's spawns, only its Tax Collectors");
                AssertEquals(model.GetBehavior<SpawnBloonsActionModel>()?.bloonType, Gildebloon.CollectorFor(elite, tier),
                    $"{id} sends its tier's Tax Collector");
                Assert(model.GetBehavior<IncreaseDamageFromTypeModel>() == null && model.GetBehavior<SpawnDeathAnimModel>() == null, $"{id} has the mod's own Tarnish and no Bloonarius death");
                Assert(Gildebloon.IsGildebloon(id), $"{id} is one of Gildebloon's tiers");
            }
        }

        foreach (var id in Gildebloon.CollectorKinds.Select(kind => kind.Id))
        {
            Assert(game.DoesBloonExist(id), $"{id} exists");
            AssertEquals(game.GetBloon(id).leakDamage, 0f, $"{id} takes no lives");
            Assert(Gildebloon.IsCollector(id) && !Gildebloon.IsGildebloon(id), $"{id} is a Tax Collector");
        }

        // Its models are added, the game's towers stay as they are (#11)
        Assert(!Gildebloon.HasTarnish(game.GetTowerFromId("Alchemist")), "The game's Alchemist has no Tarnish");
        Assert(!Gildebloon.HasCashGuard(game.GetTowerFromId("MonkeyVillage-003")), "The game's Monkey Town has no guard");
        yield break;
    }

    private const string Source = "Bloonarius";
}

/// <summary>
/// A normal Boss Challenge never gets Gildebloon, with its models in the game
/// </summary>
public class GildebloonNormalChallengeTest : BossModTest
{
    protected override IEnumerator Run()
    {
            Gildebloon.Register(Game.instance.model);
            // As the game's own Boss Challenge screen starts one, without CBC
            var dcm = DailyChallengeModel.CreateDefaultEditorModel();
            (dcm.map, dcm.mode, dcm.difficulty, dcm.name, dcm.disableSaves) = ("Tutorial", "Standard", "Medium", "Test Boss Challenge", true);
            InGameData.CreateNewInstance();
            var data = InGameData.Editable;
            (data.selectedMap, data.selectedMode, data.selectedDifficulty) = (dcm.map, dcm.mode, dcm.difficulty);
            data.SetupBossChallenge("", BossType.Bloonarius, false, false, dcm, LeaderboardScoringType.GameTime);
            yield return LoadIntoGame(data);
            var manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;
            manager.SpawnBoss(1, false);
            yield return new WaitForSecondsRealtime(1);
            AssertEquals(InGame.instance.bridge.Simulation.model.bossBloonType, "Bloonarius", "Boss type of a normal Boss Challenge");
            AssertEquals(manager.CurrentBoss?.bloonModel.id, "Bloonarius1", "A normal Boss Challenge's boss");
            // Gildebloon's glow sits on the camera, which stays from match to match: it must not come along
            Assert(GildebloonMapOoze.Shown == null, "No Gildebloon glow round a normal Boss Challenge's map");
            // nor its changes to the towers (#11)
            var match = InGame.instance.GetGameModel();
            Assert(!Gildebloon.HasTarnish(match.GetTowerFromId("Alchemist")), "No Tarnish in a match without Gildebloon");
            Assert(!Gildebloon.HasCashGuard(match.GetTowerFromId("MonkeyVillage-003")), "No guard in a match without Gildebloon");
            yield return ToMainMenu();
    }
}

/// <summary>
/// Tiers above 5, which CBC makes from tier 5: tiers 6 and 10, normal and Elite, have Gildebloon's look, steal cash, and at
/// a skull make the Repossession and send half of tier 5's Tax Collectors more for each tier above it (#25)
/// </summary>
[FullSuiteOnly("spawns tiers 6 and 10, normal and Elite")]
public class GildebloonExtraTierTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        foreach (var elite in new[] {false, true})
        {
            yield return StartMatch(elite: elite, tiers: 10, cash: 100_000);
            var manager = InGame.instance.bridge.Simulation.map.spawner.bossBloonManager;
            var match = InGame.instance.GetGameModel();
            foreach (var (tier, sent) in new[] {(6, 6), (10, 14)})
            {
                var id = Gildebloon.IdOf(elite, tier);
                AssertEquals(match.GetBloon(id).GetBehavior<SpawnBloonsActionModel>()?.spawnCount, sent, $"{id}'s Tax Collectors at a skull");

                manager.SpawnBoss(tier, false);
                yield return WaitFor(() => GildebloonBrain.Active && GildebloonLook.Look != null, $"{id} and its look", 10);
                var boss = manager.CurrentBoss!;
                AssertEquals(boss.bloonModel.id, id, "The boss on the map");
                AssertEquals(Gildebloon.TierOf(id), tier, $"The tier of {id}");
                AssertEquals(Gildebloon.IsElite(id), elite, $"{id} is Elite");
                AssertEquals(GildebloonLook.Problem, null, "The look loads");
                Assert(!GildebloonLook.Tinted, $"{id} has its own model");
                yield return WaitFor(() => GildebloonBrain.Stolen > 0, $"{id}'s Toll", 15);
                Assert(GildebloonLook.Look!.GetComponentsInChildren<MeshRenderer>().Any(part => part.sharedMaterials.Length > 1), $"{id} glows");
                yield return Screenshot($"gildebloon-tier{tier}{(elite ? "-elite" : "")}");

                var repossessions = GildebloonHud.Repossessions;
                var skull = (elite ? Gildebloon.EliteSkulls : Gildebloon.Skulls)[0];
                // Real damage: the game's skull trigger, which sends the Tax Collectors, doesn't hear SetHealth
                Hurt(boss, boss.bloonModel.maxHealth * (1 - skull + 0.01f));
                yield return WaitFor(() => GildebloonHud.Repossessions > repossessions, $"{id}'s Repossession", 10);
                Assert(Armour(boss) > 0, $"{id} has its shield");
                var collector = Gildebloon.CollectorFor(elite, tier);
                var seen = new System.Collections.Generic.HashSet<IntPtr>();
                yield return WaitForEachFrame(() =>
                {
                    foreach (var bloon in InGame.instance.GetBloons().Where(bloon => bloon.bloonModel.id == collector)) seen.Add(bloon.Pointer);
                    return seen.Count >= sent;
                }, $"{id}'s {sent} Tax Collectors, one a second", 40);
                Log($"{id}: {boss.bloonModel.maxHealth} health, shield {Armour(boss)}, {seen.Count} {collector}");

                foreach (var bloon in InGame.instance.GetBloons().ToList()) bloon.Destroy();
                yield return WaitFor(() => !GildebloonBrain.Active, $"{id} leaving", 5);
            }
            yield return ToMainMenu();
        }
    }
}

/// <summary>
/// Gildebloon guards its gold against towers that make money (#25): the upgrades that make cash do
/// <see cref="Gildebloon.CashTowerDamage"/> of their damage to it, and so do towers in a Monkey Town's reach. Two
/// Sniper Monkeys 2-0-0 shoot it, one beside a Monkey Village 0-0-3: that one does about half the damage.
/// </summary>
[FullSuiteOnly("two Snipers shoot it, one in a Monkey Town")]
public class GildebloonCashGuardTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var game = Game.instance.model;
        var cashTowers = Gildebloon.CashTowers(game);
        foreach (var (tower, makesCash) in new[]
                 {
                     ("SniperMonkey-030", false), ("SniperMonkey-040", true), ("SniperMonkey-050", true), ("SniperMonkey-Paragon", true),
                     ("HeliPilot-030", false), ("HeliPilot-040", true), ("EngineerMonkey-003", false), ("EngineerMonkey-004", true),
                     ("MonkeyBuccaneer-002", false), ("MonkeyBuccaneer-003", true), ("Alchemist-002", false), ("Alchemist-003", true),
                     ("DartMonkey-502", false), ("SuperMonkey-400", true), ("Druid-040", true)
                 })
            AssertEquals(cashTowers.Contains(tower), makesCash, $"{tower} makes cash");

        yield return StartMatch(cash: 20000, health: 30, speed: 0.2f);
        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        yield return UntilBossArrives();
        var position = manager.CurrentBoss!.Position;

        // the guard is the match's, not the game's (#11)
        game = InGame.instance.GetGameModel();
        Assert(Gildebloon.HasCashGuard(game.GetTowerFromId("SniperMonkey-040")), "The match's Supply Drop has the guard");
        Assert(Gildebloon.HasCashGuard(game.GetTowerFromId("MonkeyVillage-003")), "The match's Monkey Town has the guard");
        Assert(!Gildebloon.HasCashGuard(Game.instance.model.GetTowerFromId("MonkeyVillage-003")), "The game's Monkey Town has no guard");

        // a Sniper far from the Monkey Town, and one beside it
        CreateTowerAt(bridge, new Vector2(position.X + 30, position.Y - 10), game.GetTowerFromId("SniperMonkey-200"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X - 22, position.Y + 22), game.GetTowerFromId("MonkeyVillage-003"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X - 22, position.Y + 50), game.GetTowerFromId("SniperMonkey-200"), costOverride: 0);
        yield return WaitFor(() => bridge.Simulation.towerManager.GetTowersByBaseId("SniperMonkey").ToList().Count == 2 &&
                                   bridge.Simulation.towerManager.GetTowersByBaseId("MonkeyVillage").ToList().Count == 1, "Two Snipers and a Monkey Town", 10);
        var town = bridge.Simulation.towerManager.GetTowersByBaseId("MonkeyVillage").ToList()[0];
        var snipers = bridge.Simulation.towerManager.GetTowersByBaseId("SniperMonkey").ToList();
        var near = snipers.OrderBy(s => (s.Position.X - town.Position.X) * (s.Position.X - town.Position.X) + (s.Position.Y - town.Position.Y) * (s.Position.Y - town.Position.Y)).First();
        var far = snipers.First(s => s.Pointer != near.Pointer);

        // only Gildebloon to shoot at
        var start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - start < 12)
        {
            foreach (var other in InGame.instance.GetBloons().Where(bloon => !bloon.bloonModel.isBoss).ToList()) other.Destroy();
            yield return null;
        }

        Log($"damage: beside the Monkey Town {near.damageDealt}, away from it {far.damageDealt}");
        Assert(far.damageDealt > 0, "The Sniper away from the Monkey Town hurt it");
        var share = near.damageDealt / (double) far.damageDealt;
        Assert(share > Gildebloon.CashTowerDamage * 0.7 && share < Gildebloon.CashTowerDamage * 1.3,
            $"The Sniper in the Monkey Town does about {Gildebloon.CashTowerDamage:P0}: {share:P0}");
        yield return ToMainMenu();
    }
}
