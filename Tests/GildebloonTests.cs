using System;
using System.Collections;
using System.Linq;
using Il2CppAssets.Scripts.Data.Boss;
using Il2CppAssets.Scripts.Models.Bloons.Behaviors;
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
            for (var tier = 1; tier <= TierMath.VanillaTiers; tier++)
            {
                var id = BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>().ModelId(elite, tier);
                Assert(game.DoesBloonExist(id), $"{id} exists");
                var model = game.GetBloon(id);
                AssertEquals(model.maxHealth, (elite ? Gildebloon.EliteHealth : Gildebloon.Health)[tier - 1], $"{id} health");
                Assert(Approximately(model.speed, Gildebloon.Speed[tier - 1]), $"{id} speed {model.speed}");
                Assert(model.isBoss, $"{id} is a boss");
                Assert(SameValues(SkullModifier.GetSkulls(model), elite ? Gildebloon.EliteSkulls : Gildebloon.Skulls),
                    $"{id} skulls {Show(SkullModifier.GetSkulls(model))}");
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

        // Tiers above 5 are made from its tier 5, like the game's bosses'
        var options = new BossOptions {Boss = Gildebloon.Boss, Elite = true, Tiers = 7};
        AssertEquals(ExtraTiers.MissingVanillaTier(game, options), null, "Every tier has a source model");
        AssertEquals(options.SourceId(7), "GildebloonElite5", "Tier 7's source");

        // Share codes with it are version 8, by name, and read back the same (#25)
        var dcm = BossMode.DefaultDcm(options);
        var code = Persistence.SetupCode.Encode(options, dcm);
        Assert(code.StartsWith(Persistence.SetupCode.Version8Prefix), $"A code with Gildebloon is version 8: {code}");
        Assert(Persistence.CodeFormat.Contents(code).Contains("\"Gildebloon\""), "The code has it by name");
        Assert(Persistence.SetupCode.TryDecode(code, out var read, out _, out var problem), $"The code loads: {problem}");
        AssertEquals(read, options.Sanitized(), "Options read from the code");
        var mixed = new BossOptions {Tiers = 2, TierBosses = "Lych,GildebloonElite"};
        Assert(Persistence.SetupCode.Encode(mixed, dcm).StartsWith(Persistence.SetupCode.Version8Prefix), "A tier with it is version 8 too");
        Assert(!Persistence.SetupCode.Encode(new BossOptions {Tiers = 1, TierBosses = ",Gildebloon"}, dcm)
            .StartsWith(Persistence.SetupCode.Version8Prefix), "A tier that isn't played doesn't count");

        // Its models are added, the game's towers stay as they are (#11)
        Assert(!Gildebloon.HasTarnish(game.GetTowerFromId("Alchemist")), "The game's Alchemist has no Tarnish");
        Assert(!Gildebloon.HasCashGuard(game.GetTowerFromId("MonkeyVillage-003")), "The game's Monkey Town has no guard");
        yield break;
    }

    private const string Source = "Bloonarius";
}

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
        var options = new BossOptions {Tiers = 3, SpawnRounds = "40,42,44", TierBosses = "Lych,GildebloonElite,Bloonarius"};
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
/// A normal Boss Challenge never gets Gildebloon, with its models in the game
/// </summary>
public class GildebloonNormalChallengeTest : BossModTest
{
    protected override IEnumerator Run()
    {
            Gildebloon.Register(Game.instance.model);
            yield return LoadIntoGame(SetupBossChallenge(BaseDcm(), BossType.Bloonarius));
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
/// Gildebloon's own abilities (#25): it steals cash into a shield, seizes a Banana Farm next to it at a skull, and
/// pays back what it stole, with interest, when it is beaten
/// </summary>
[FullSuiteOnly("plays Toll, a Repossession and the Payout to victory")]
public class GildebloonBrainTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 20000;
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));

        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        bridge.SetFastForward(true);
        bridge.StartRound();
        yield return WaitFor(() => manager.CurrentBoss != null, "Gildebloon arriving", 90);
        var boss = manager.CurrentBoss!;

        // Toll: two thefts later the cash went down by what the Vault holds; a Toll gives no shield
        var before = bridge.GetCash(-1);
        yield return WaitFor(() => GildebloonBrain.TotalStolen >= 2 * 20000 * GildebloonBrain.TollShare * 0.9, "Two thefts", 60);
        var stolen = GildebloonBrain.Stolen;
        Log($"stolen {stolen}, cash {before} -> {bridge.GetCash(-1)}, shield {boss.CurrentArmourAmount}");
        Assert(stolen > 0, "It stole cash");
        Assert(bridge.GetCash(-1) <= before - stolen + 1, $"Cash went down by what it stole: {before} -> {bridge.GetCash(-1)}, stolen {stolen}");
        // A share of the cash, no cap: two thefts of 2 % of $20,000
        Assert(stolen >= 2 * 20000 * GildebloonBrain.TollShare * 0.9, $"It took a share of the cash: {stolen}");
        AssertEquals(GildebloonBrain.Armour(boss), 0f, "A Toll gives no shield");
        AssertEquals(InGame.instance.bridge.Simulation.cashSpent.Value, 0.0, "Stealing isn't cash spent");
        yield return new WaitForSecondsRealtime(0.5f);
        AssertNotNull(GildebloonHud.Panel, "The Vault is shown");

        // Repossession: a Banana Farm next to it is seized at its first skull
        var position = boss.Position;
        CreateTowerAt(bridge, new Vector2(position.X + 25, position.Y + 30), InGame.instance.GetGameModel().GetTowerFromId("BananaFarm"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X - 20, position.Y - 35), InGame.instance.GetGameModel().GetTowerFromId("DartMonkey"), costOverride: 0);
        yield return WaitFor(() => bridge.Simulation.towerManager.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList().Count > 0, "The farm");
        var farm = bridge.Simulation.towerManager.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList()[0];
        var beforeSkull = GildebloonBrain.Stolen;
        var cashBefore = bridge.GetCash(-1);
        // At normal speed while the skull's effects are checked: the farm is seized for SeizeSeconds of the game's time,
        // which the tests' fast forward would run through in the seconds the checks below take
        bridge.SetFastForward(false);
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitFor(() => GildebloonBrain.SeizedCount > 0, "A farm seized", 5);
        Assert(farm.IsAttackingDisabled, "The seized farm makes no money");
        Assert(farm.IsSellingBlocked, "The seized farm can't be sold");
        Log($"at the skull: vault {beforeSkull} -> {GildebloonBrain.Stolen}, cash {cashBefore} -> {bridge.GetCash(-1)}");
        Assert(GildebloonBrain.Stolen >= beforeSkull + cashBefore * GildebloonBrain.SkullShare - 1,
            "It seized a share of the cash at the skull, with no cap");
        // The skull's cash is its shield: times its tier's shield per dollar, at most SkullShield of its health
        var perCash = GildebloonBrain.ShieldPerCashFor(false, TierMath.TierOf(boss.bloonModel.id));
        var seized = GildebloonBrain.Stolen - beforeSkull;
        var shield = Math.Min(seized * perCash, Math.Ceiling(boss.bloonModel.maxHealth * GildebloonBrain.SkullShield));
        Log($"shield {GildebloonBrain.Armour(boss)} for {seized} seized, {GildebloonBrain.ShieldSecondsLeft:0.0} s left");
        Assert(Math.Abs(GildebloonBrain.Armour(boss) - shield) < 2 * perCash, $"Shield {GildebloonBrain.Armour(boss)}, expected {shield}");
        Assert(GildebloonBrain.ShieldSecondsLeft > GildebloonBrain.ShieldSeconds, "The shield lasts its seconds after the skull's invulnerability");
        // While it is up it moves at half speed
        var from = boss.DistanceTraveled;
        var startedAt = bridge.Simulation.time.elapsed;
        yield return new WaitForSecondsRealtime(0.5f);
        var speed = (boss.DistanceTraveled - from) / Math.Max(1, bridge.Simulation.time.elapsed - startedAt);
        Log($"shielded speed {speed:0.000} per frame, its own {boss.bloonModel.speedFrames:0.000}");
        Assert(speed < boss.bloonModel.speedFrames * 0.75f, $"It is slowed while shielded: {speed} per frame");
        Assert(GildebloonHud.ShieldShown > 0.5f, $"The shield bar shows it: {GildebloonHud.ShieldShown}");
        // Under the skulls, like the game's bar for Diamondback's tail (#27)
        var panelUi = AssertNotNull(UnityEngine.Object.FindObjectOfType<Il2CppAssets.Scripts.Unity.UI_New.InGame.Races.BossUI>(), "No boss panel")!;
        var hpBar = panelUi.hpBarImg.transform.parent.GetComponent<RectTransform>();
        var shieldBar = AssertNotNull(GildebloonHud.ShieldBar, "The shield bar is up")!;
        var hpCorners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
        var barCorners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
        hpBar.GetWorldCorners(hpCorners);
        shieldBar.GetWorldCorners(barCorners);
        Log($"health bar {hpCorners[0]}..{hpCorners[2]}, shield bar {barCorners[0]}..{barCorners[2]}");
        Assert(barCorners[1].y <= hpCorners[0].y + 1, "The shield bar's top is under the health bar's bottom");
        Assert(barCorners[0].x >= hpCorners[0].x - 1 && barCorners[2].x <= hpCorners[2].x + 1, "The shield bar is within the health bar's width");
        yield return new WaitForSecondsRealtime(0.1f);
        yield return Screenshot("gildebloon-repossession-ring");
        yield return new WaitForSecondsRealtime(0.3f);
        Assert(GildebloonHud.Repossessions > 0, "The Repossession was shown");
        var banner = AssertNotNull(GildebloonHud.Banner, "The Repossession banner shows")!;
        Log($"banner: {banner.Shown().Replace('\n', '/')}; frozen {GildebloonBrain.FrozenCount}, padlocks {GildebloonSeizeLook.PadlockCount}");
        // In the player's language, which need not be English, as the game shows it (#291)
        var repossessionTitle = GildebloonTexts.GildebloonRepossessionTitle.Shown();
        var oneFarm = GildebloonTexts.GildebloonFarmLocked.Shown(GildebloonBrain.SeizeSeconds);
        Assert(banner.Shown().StartsWith(ScreenText.Plain(repossessionTitle), StringComparison.Ordinal) && banner.Shows(oneFarm),
            $"Banner: {banner.Shown()}");
        Assert(GildebloonHud.CashShown > 0, "What it took showed at the cash");
        Assert(GildebloonSeizeLook.RingsShown > 0, "The ring showed how far it reached");
        AssertEquals(GildebloonSeizeLook.PadlockCount, GildebloonBrain.SeizedCount + GildebloonBrain.FrozenCount, "A padlock over each seized tower");
        yield return Screenshot("gildebloon-repossession");

        // The banner says what it took, a line each, in the right form
        string Lines(double cash, int frozen, int farms) =>
            string.Join(" / ", GildebloonHud.BannerLines(new GildebloonBrain.Repossession(cash, frozen, farms, 50, boss)));
        AssertEquals(Lines(2400, 1, 0), $"-$2,400 / {GildebloonTexts.GildebloonTowerFrozen.Shown(GildebloonBrain.FreezeSeconds)}", "One tower");
        AssertEquals(Lines(2400, 30, 2), $"-$2,400 / {GildebloonTexts.GildebloonTowersFrozen.Shown(30, GildebloonBrain.FreezeSeconds)} / " +
            GildebloonTexts.GildebloonFarmsLocked.Shown(2, GildebloonBrain.SeizeSeconds), "Many towers and farms");
        AssertEquals(Lines(80, 0, 1), $"-$80 / {oneFarm}", "One farm");
        AssertEquals(GildebloonHud.BannerText(new GildebloonBrain.Repossession(80, 0, 0, 50, boss)),
            repossessionTitle + "\n<size=60%>-$80</size>", "Only cash");

        // The Vault lies under the tower menu, like the boss panel (#25)
        var menu = Il2CppAssets.Scripts.Unity.UI_New.InGame.TowerSelectionMenu.TowerSelectionMenu.instance;
        var farmView = InGame.instance.bridge.GetAllTowers().ToList().First(tower => tower.tower.Pointer == farm.Pointer);
        menu.SelectTower(farmView);
        yield return new WaitForSecondsRealtime(1);
        var line = AssertNotNull(GildebloonHud.SeizedLine, "The selected farm's time left shows")!;
        Assert(Enumerable.Range(1, GildebloonBrain.SeizeSeconds).Any(seconds => line.ShowsExactly(GildebloonTexts.GildebloonSeizedFor.Shown(seconds))),
            $"Seized line: {line.Shown()}");
        yield return Screenshot("gildebloon-tower-menu");
        Assert(!GildebloonHud.Panel!.gameObject.activeSelf, "The Vault makes way for the tower menu");
        var panel = AssertNotNull(GildebloonHud.Panel, "The Vault")!.transform;
        var bossUi = UnityEngine.Object.FindObjectOfType<Il2CppAssets.Scripts.Unity.UI_New.InGame.Races.BossUI>()!.transform;
        while (bossUi.parent != null && bossUi.parent != panel.parent) bossUi = bossUi.parent;
        AssertEquals(panel.GetSiblingIndex(), bossUi.GetSiblingIndex() + 1, "The Vault comes right after the boss panel");
        menu.DeselectTower();

        // Payout: beaten, it pays back what it stole, with interest
        var vault = GildebloonBrain.Stolen;
        PlaceStrongTower(InGame.instance.GetGameModel().GetTowerFromId("DartMonkey"));
        bridge.SetFastForward(true);
        var start = Time.realtimeSinceStartup;
        while (!bridge.Simulation.gameWon)
        {
            if (Time.realtimeSinceStartup - start > 240) Fail("Gildebloon wasn't beaten");
            if (!bridge.AreRoundsActive()) bridge.StartRound();
            yield return null;
        }

        Log($"payout {GildebloonBrain.LastPayout} for a vault of at least {vault}, farm released {!farm.IsAttackingDisabled}");
        Assert(GildebloonBrain.LastPayout >= Math.Floor(vault * GildebloonBrain.PayoutFactor), "It paid back what it stole, with interest");
        Assert(!farm.IsAttackingDisabled && !farm.IsSellingBlocked, "The farm is released when it is beaten");
        yield return null;
        AssertEquals(GildebloonSeizeLook.PadlockCount, 0, "The padlocks are gone when it is beaten");

        // The victory screen names Gildebloon and shows its portrait, not Bloonarius's
        Il2CppAssets.Scripts.Unity.UI_New.GameOver.BossVictoryScreen? screen = null;
        yield return WaitFor(() => (screen = UnityEngine.Object.FindObjectOfType<Il2CppAssets.Scripts.Unity.UI_New.GameOver.BossVictoryScreen>()) != null,
            "The victory screen", 30);
        yield return new WaitForSecondsRealtime(2);
        // Gildebloon's name is the same in every language; the game's own text around it is not (#291)
        var title = screen!.defeatedBossTxt.Shown();
        Log($"victory screen: {title} (as held: {screen.defeatedBossTxt.text})");
        Assert(title.Contains(Gildebloon.Name, StringComparison.OrdinalIgnoreCase), $"The victory screen names Gildebloon: {title}");
        Assert(!title.Contains(CbcApi.NameOf(CbcApi.HostOf(Gildebloon.Boss)), StringComparison.OrdinalIgnoreCase),
            $"The victory screen doesn't name Bloonarius: {title}");
        yield return Screenshot("gildebloon-victory");
        yield return ToMainMenu();
    }
}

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
        yield return WaitFor(() => GildebloonLook.TarnishHits > before, "An Alchemist's hit tarnishing it", 40);
        Log($"tarnished {GildebloonLook.TarnishHits - before} times, last animation {GildebloonLook.LastAnimation}");
        yield return ToMainMenu();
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
/// Skittish: a big hit makes Gildebloon dash ahead, but never out of the exit, which a boss leaves by well before the end
/// of the path (#46): near it the dash is shorter, and at it there is none. On two maps with their exits at different places.
/// </summary>
[FullSuiteOnly("hits it on two maps, and lets it leak")]
public class GildebloonSkittishTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        foreach (var map in new[] {"MonkeyMeadow", "Cornfield"})
        {
            foreach (var (before, dash) in new[] {(400f, Gildebloon.DashDistance), (60f, 30f), (20f, 0f)})
            {
                var dcm = WeakBossDcm();
                dcm.map = map;
                dcm.bloonModifiers.healthMultipliers.boss = 1;
                dcm.bloonModifiers.bossSpeedMultiplier = 0.1f;
                yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"}));
                var sim = InGame.instance.bridge.Simulation;
                var manager = sim.map.spawner.bossBloonManager;
                manager.SpawnBoss(1, false);
                yield return WaitFor(() => GildebloonBrain.Active, "Gildebloon", 10);
                var boss = manager.CurrentBoss!;
                var exit = GildebloonBrain.ExitOf(boss);
                boss.SetPath(boss.path, exit - before, true);
                yield return new WaitForSecondsRealtime(0.5f);
                Assert(!boss.IsDestroyed, $"It is on the map {before} before the exit");

                var (at, dashes) = (boss.DistanceTraveled, GildebloonBrain.Dashes);
                boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.87f));
                yield return new WaitForSecondsRealtime(0.7f);
                Assert(!boss.IsDestroyed && !sim.GameOver, $"{map}: hit {before} before the exit it is still on the map");
                var moved = boss.DistanceTraveled - at;
                Log($"{map}: hit at {at:0.0}, {exit - at:0.0} before the exit, it moved {moved:0.0}");
                AssertEquals(GildebloonBrain.Dashes - dashes, dash > 0 ? 1 : 0, $"{map}: dashes {before} before the exit");
                Assert(Math.Abs(moved - dash) < 8, $"{map}: hit {before} before the exit it moves about {dash}: {moved:0.0}");

                if (dash == 0)
                {
                    // Where it leaks: the exit is where the brain thinks it is
                    boss.SetPath(boss.path, exit - 4, true);
                    yield return new WaitForSecondsRealtime(0.2f);
                    Assert(!boss.IsDestroyed, $"{map}: 4 before the exit it is still on the map");
                    boss.SetPath(boss.path, exit + 4, true);
                    yield return WaitFor(() => boss.IsDestroyed || sim.GameOver, $"{map}: past the exit it leaks", 3);
                }
                yield return ToMainMenu();
            }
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
        Log($"health {start} -> {boss.health}, shield {GildebloonBrain.Armour(boss)}, stolen {GildebloonBrain.TotalStolen}");
        AssertEquals(GildebloonBrain.Armour(boss), 0f, "Tolls give no shield, however rich the player");
        Assert(boss.health < start, $"A Dart Monkey hurts it while the player is rich: {start} -> {boss.health}");
        yield return ToMainMenu();
    }
}

/// <summary>
/// The shield from a skull runs out (#25): after the skull's invulnerability and its <see cref="GildebloonBrain.ShieldSeconds"/>
/// it is gone even if no tower broke it, the look plays VaultBreak, and Gildebloon moves at its own speed again
/// </summary>
[FullSuiteOnly("waits out a skull's shield")]
public class GildebloonShieldTimeTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 50_000;
        dcm.bloonModifiers.healthMultipliers.boss = 1;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));

        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        bridge.SetFastForward(true);
        bridge.StartRound();
        yield return WaitFor(() => manager.CurrentBoss != null, "Gildebloon arriving", 90);
        var boss = manager.CurrentBoss!;
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => GildebloonBrain.Armour(boss) > 0, "The skull's shield", 10);
        var shieldAt = bridge.Simulation.time.elapsed;
        // On fast forward the test sees the shield a frame after it came, some simulation frames late, so it times what was left then
        var left = GildebloonBrain.ShieldSecondsLeft;
        Log($"shield {GildebloonBrain.Armour(boss)}, {left:0.0} s");
        const float full = GildebloonBrain.ShieldSeconds + Gildebloon.SkullSeconds;
        Assert(left > full - 2 && left <= full + 0.05f, $"The skull and its shield last {full} s: {left:0.0} s left when seen");

        yield return WaitForEachFrame(() => GildebloonBrain.Armour(boss) <= 0, "The shield running out", 30);
        var lasted = (bridge.Simulation.time.elapsed - shieldAt) / (float) BossTimer.FramesPerSecond;
        Log($"the shield lasted {lasted:0.0} s; last animation {GildebloonLook.LastAnimation}");
        Assert(Math.Abs(lasted - left) <= 0.5f, $"It lasted the {left:0.0} s it had left: {lasted:0.0}");
        yield return WaitForEachFrame(() => GildebloonLook.LastAnimation == "VaultBreak", "VaultBreak as it goes", 3);

        // its own speed again
        var from = boss.DistanceTraveled;
        var frames = bridge.Simulation.time.elapsed;
        yield return new WaitForSecondsRealtime(0.5f);
        var speed = (boss.DistanceTraveled - from) / System.Math.Max(1, bridge.Simulation.time.elapsed - frames);
        Assert(speed > boss.bloonModel.speedFrames * 0.85f, $"Its own speed without the shield: {speed} per frame of {boss.bloonModel.speedFrames}");
        yield return ToMainMenu();
    }
}

/// <summary>
/// The towers seized at a skull (#25): held in every frame until their time is up, a Dart Monkey for
/// <see cref="GildebloonBrain.FreezeSeconds"/> and a Banana Farm, which can't be sold either, for
/// <see cref="GildebloonBrain.SeizeSeconds"/>, and then free while Gildebloon is still there
/// </summary>
[FullSuiteOnly("waits until the seized towers are free again")]
public class GildebloonHoldTimeTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.bloonModifiers.healthMultipliers.boss = 30;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        yield return UntilBossArrives();
        var bridge = InGame.instance.bridge;
        var towers = bridge.Simulation.towerManager;
        var boss = bridge.Simulation.map.spawner.bossBloonManager.CurrentBoss!;
        var position = boss.Position;
        var match = InGame.instance.GetGameModel();
        // CreateTowerAt puts a tower about 60 to the left of where it is asked to (seen 2026-12-22): these end up 46 and 29 from it
        CreateTowerAt(bridge, new Vector2(position.X + 25, position.Y + 30), match.GetTowerFromId("BananaFarm"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(position.X + 45, position.Y - 25), match.GetTowerFromId("DartMonkey"), costOverride: 0);
        yield return WaitFor(() => towers.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList().Count > 0 &&
                                   towers.GetTowersByBaseId("DartMonkey").ToList().Count > 0, "The farm and the monkey", 10);
        var farm = towers.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList()[0];
        var monkey = towers.GetTowersByBaseId("DartMonkey").ToList()[0];
        // At normal speed a frame of the test is one or two of the simulation's
        bridge.SetFastForward(false);
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => GildebloonBrain.SeizedCount > 0, "The towers seized", 5);
        var start = bridge.Simulation.time.elapsed;
        // The test sees it a few simulation frames late, so it times what is left then
        var held = GildebloonBrain.SeizedNow();
        AssertEquals((GildebloonBrain.SeizedCount, GildebloonBrain.FrozenCount), (1, 1), "One farm locked and one tower frozen");

        foreach (var (tower, isFarm, seconds) in new[] {(monkey, false, GildebloonBrain.FreezeSeconds), (farm, true, GildebloonBrain.SeizeSeconds)})
        {
            var name = tower.towerModel.baseId;
            var left = held.First(entry => entry.Farm == isFarm).SecondsLeft;
            Assert(left > seconds - 1 && left <= seconds, $"The {name} is held for {seconds} s: {left:0.00} s left when seen");
            float Passed() => (bridge.Simulation.time.elapsed - start) / (float) BossTimer.FramesPerSecond;
            yield return WaitForEachFrame(() =>
            {
                if (!tower.IsAttackingDisabled) return true;
                AssertEquals(tower.IsSellingBlocked, isFarm, $"Whether the {name} can't be sold after {Passed():0.0} s");
                return false;
            }, $"The {name} going free", seconds + 10);
            Log($"the {name} was held for {Passed():0.00} s of the {left:0.00} it had left");
            Assert(Math.Abs(Passed() - left) <= 0.25f, $"The {name} was held for the {left:0.00} s it had left: {Passed():0.00}");
            Assert(!tower.IsSellingBlocked, $"The {name} can be sold again");
        }
        Assert(!boss.IsDestroyed, "Gildebloon is still there");
        AssertEquals(GildebloonBrain.SeizedCount + GildebloonBrain.FrozenCount, 0, "Nothing is seized any more");
        yield return ToMainMenu();
    }
}

/// <summary>
/// A Tax Collector that leaks takes its kind's share of the cash and no lives (#25): a MOAB 5 %, a BFB 8 %, a ZOMG 10 %,
/// a fortified ZOMG 12 %
/// </summary>
public class GildebloonCollectorLeakTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 100_000;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
        var bridge = InGame.instance.bridge;

        foreach (var kind in Gildebloon.CollectorKinds)
        {
            InGame.instance.SpawnBloons(kind.Id, 1, 0);
            yield return WaitFor(() => InGame.instance.GetBloons().Any(bloon => bloon.bloonModel.id == kind.Id), $"A {kind.Source} Tax Collector", 5);
            var collector = InGame.instance.GetBloons().First(bloon => bloon.bloonModel.id == kind.Id);
            var cash = bridge.GetCash(-1);
            var lives = InGame.instance.GetHealth();
            collector.Leaked();
            yield return null;
            var taken = cash - bridge.GetCash(-1);
            Log($"{kind.Id} leaked: took {taken} of {cash}, lives {lives} -> {InGame.instance.GetHealth()}");
            AssertEquals(taken, System.Math.Floor(cash * kind.Share), $"A leaking {kind.Source} takes {kind.Share:P0}");
            AssertEquals(InGame.instance.GetHealth(), lives, $"A leaking {kind.Source} takes no lives");
        }
        yield return ToMainMenu();
    }
}

/// <summary>
/// Elite's Interest (#25): while nothing hits it its Vault grows, which is paid back, and gives it no shield (the
/// shield comes only at a skull)
/// </summary>
[FullSuiteOnly("waits for an Elite's Interest")]
public class GildebloonInterestTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Elite = true, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 50_000;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));

        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        var interest = 0.0;
        void Added(double amount) => interest += amount;
        GildebloonBrain.InterestAdded += Added;
        try
        {
            bridge.SetFastForward(true);
            bridge.StartRound();
            yield return WaitFor(() => manager.CurrentBoss != null, "Elite Gildebloon arriving", 90);
            yield return WaitFor(() => GildebloonBrain.Stolen > 0, "A Toll", 20);
            yield return WaitFor(() => interest > 0, "Interest while nothing hits it", 20);
            yield return WaitForEachFrame(() => GildebloonLook.CurrentAnimation == "Interest", "The Interest animation", 15);
            var stolen = GildebloonBrain.TotalStolen;
            Log($"interest {interest}, vault {GildebloonBrain.Stolen}, stolen from the cash {stolen}");
            Assert(GildebloonBrain.Stolen >= stolen + interest - 1, "The Vault holds what it stole and its Interest");
            AssertEquals(GildebloonBrain.Armour(manager.CurrentBoss!), 0f, "Interest gives no shield");
        }
        finally
        {
            GildebloonBrain.InterestAdded -= Added;
        }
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

        var options = new BossOptions {Boss = Gildebloon.Boss, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.startRules.cash = 20000;
        dcm.bloonModifiers.healthMultipliers.boss = 30;
        dcm.bloonModifiers.bossSpeedMultiplier = 0.2f;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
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
            Assert(ms < 0.7, $"Gildebloon takes {ms:0.000} ms a frame");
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
        var projectiles = InGame.instance.GetProjectiles().Count;
        var start = FrameTicks(boss);
        var frames = 0;
        var began = UnityEngine.Time.realtimeSinceStartup;
        while (UnityEngine.Time.realtimeSinceStartup - began < 4)
        {
            frames++;
            yield return null;
        }
        var ms = (FrameTicks(boss) - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames;
        projectiles = (projectiles + InGame.instance.GetProjectiles().Count) / 2;
        Log($"{name}: {ms:0.000} ms a frame, {frames} frames, about {projectiles} projectiles, now {InGame.instance.GetBloons().Count} bloons");
        Assert(projectiles >= 200, $"Many projectiles are out: {projectiles}");
        // 2026-12-22: 0.6 ms, and 1.5 when it went through every projectile and bloon each frame; a busy frame varies by 0.1
        Assert(ms < 0.9, $"Gildebloon takes {ms:0.000} ms a frame {name}");
    }
}

/// <summary>In CHIMPS it pays back what is in its Vault and no more, which it learns from the tick's context</summary>
public class GildebloonChimpsPayoutTest : GildebloonTest
{
    protected virtual bool Elite => false;

    protected override IEnumerator RunOn()
    {
        var options = new BossOptions {Boss = Gildebloon.Boss, Elite = Elite, Tiers = 1, SpawnRounds = "40"};
        var dcm = WeakBossDcm();
        dcm.mode = BossOptions.ChimpsMode;
        dcm.startRules.cash = 20000;
        yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));

        var bridge = InGame.instance.bridge;
        var manager = bridge.Simulation.map.spawner.bossBloonManager;
        bridge.SetFastForward(true);
        bridge.StartRound();
        yield return WaitFor(() => manager.CurrentBoss != null, "Gildebloon arriving", 90);
        yield return WaitFor(() => GildebloonBrain.Stolen > 0, "A theft", 30);
        if (Elite)
        {
            // Long enough without a hit for Interest, which CHIMPS must not add (#3)
            var interest = 0.0;
            void Added(double amount) => interest += amount;
            GildebloonBrain.InterestAdded += Added;
            try
            {
                var quiet = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - quiet < 5) yield return null;
            }
            finally
            {
                GildebloonBrain.InterestAdded -= Added;
            }
            AssertEquals(interest, 0.0, "No Interest in CHIMPS");
            AssertEquals(GildebloonBrain.Stolen, GildebloonBrain.TotalStolen, "The Vault holds only what it took");
        }
        PlaceStrongTower(InGame.instance.GetGameModel().GetTowerFromId("DartMonkey"));
        var start = Time.realtimeSinceStartup;
        while (!bridge.Simulation.gameWon)
        {
            if (Time.realtimeSinceStartup - start > 240) Fail("Gildebloon wasn't beaten");
            if (!bridge.AreRoundsActive()) bridge.StartRound();
            yield return null;
        }

        Log($"CHIMPS payout {GildebloonBrain.LastPayout}, stolen {GildebloonBrain.TotalStolen}");
        Assert(GildebloonBrain.LastPayout > 0, "It paid the Vault back");
        Assert(GildebloonBrain.LastPayout <= GildebloonBrain.TotalStolen, "No extra on top in CHIMPS");
        yield return ToMainMenu();
    }
}

/// <summary>Elite in CHIMPS (#3): no Interest, so the Payout is still only what it took</summary>
public class GildebloonEliteChimpsPayoutTest : GildebloonChimpsPayoutTest
{
    protected override bool Elite => true;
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
            var options = new BossOptions {Boss = Gildebloon.Boss, Elite = elite, Tiers = 10};
            var dcm = WeakBossDcm();
            dcm.startRules.cash = 100_000;
            yield return LoadIntoGame(BossGameLauncher.BuildInGameData(dcm, options));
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

                var repossessions = GildebloonHud.Repossessions;
                var skull = (elite ? Gildebloon.EliteSkulls : Gildebloon.Skulls)[0];
                // Real damage: the game's skull trigger, which sends the Tax Collectors, doesn't hear SetHealth
                boss.Damage(boss.bloonModel.maxHealth * (1 - skull + 0.01f), null, false, false, false, null, Il2Cpp.BloonProperties.None,
                    Il2Cpp.BloonProperties.None, false, true, true, true, new Il2CppSystem.Nullable<int>());
                yield return WaitFor(() => GildebloonHud.Repossessions > repossessions, $"{id}'s Repossession", 10);
                Assert(GildebloonBrain.Armour(boss) > 0, $"{id} has its shield");
                var collector = Gildebloon.CollectorFor(elite, tier);
                var seen = new System.Collections.Generic.HashSet<IntPtr>();
                yield return WaitForEachFrame(() =>
                {
                    foreach (var bloon in InGame.instance.GetBloons().Where(bloon => bloon.bloonModel.id == collector)) seen.Add(bloon.Pointer);
                    return seen.Count >= sent;
                }, $"{id}'s {sent} Tax Collectors, one a second", 40);
                Log($"{id}: {boss.bloonModel.maxHealth} health, shield {GildebloonBrain.Armour(boss)}, {seen.Count} {collector}");

                foreach (var bloon in InGame.instance.GetBloons().ToList()) bloon.Destroy();
                yield return WaitFor(() => !GildebloonBrain.Active, $"{id} leaving", 5);
            }
            yield return ToMainMenu();
        }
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
