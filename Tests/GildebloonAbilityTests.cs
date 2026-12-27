using System;
using System.Collections;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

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
        AssertEquals(Lines(2400, 1, 0), $"-{GildebloonHud.Money(2400)} / {GildebloonTexts.GildebloonTowerFrozen.Shown(GildebloonBrain.FreezeSeconds)}", "One tower");
        AssertEquals(Lines(2400, 30, 2), $"-{GildebloonHud.Money(2400)} / {GildebloonTexts.GildebloonTowersFrozen.Shown(30, GildebloonBrain.FreezeSeconds)} / " +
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
        Assert(GildebloonHud.Panel!.gameObject.activeSelf, "The Vault stays beside the tower menu");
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
/// Skittish needs <see cref="Gildebloon.SkittishShare"/> of its health within a second, and rests for
/// <see cref="Gildebloon.DashCooldownSeconds"/> after a dash: a small hit makes none, nor does a big one right after a dash
/// </summary>
public class GildebloonSkittishCooldownTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        yield return SpawnGildebloon(0);
        var boss = CurrentBoss;
        var time = InGame.instance.bridge.Simulation.time;
        yield return new WaitForSecondsRealtime(0.5f);

        yield return Hit(0.06f);
        AssertEquals(GildebloonBrain.Dashes, 0, "Dashes after losing 6 % of its health");
        // over a second later: the two don't add up
        yield return new WaitForSecondsRealtime(1.2f);
        yield return Hit(0.12f);
        AssertEquals(GildebloonBrain.Dashes, 1, "Dashes after losing 12 %");
        var dashed = time.elapsed;

        yield return new WaitForSecondsRealtime(1.2f);
        yield return Hit(0.12f);
        var since = (time.elapsed - dashed) / (float) BossTimer.FramesPerSecond;
        Assert(since < Gildebloon.DashCooldownSeconds, $"The next hit came while it rests: {since:0.0} s after the dash");
        AssertEquals(GildebloonBrain.Dashes, 1, $"Dashes after another 12 %, {since:0.0} s after the dash");

        yield return WaitFor(() => time.elapsed - dashed > (Gildebloon.DashCooldownSeconds + 0.3f) * BossTimer.FramesPerSecond, "Its rest", 10);
        yield return Hit(0.12f);
        AssertEquals(GildebloonBrain.Dashes, 2, "Dashes after 12 % once it has rested");
        yield return ToMainMenu();

        // healed first, so it never comes to a skull
        IEnumerator Hit(float share)
        {
            boss.SetHealth(boss.bloonModel.maxHealth);
            yield return new WaitForSecondsRealtime(0.1f);
            boss.SetHealth((int) (boss.bloonModel.maxHealth * (1 - share)));
            yield return new WaitForSecondsRealtime(0.2f);
        }
    }
}

/// <summary>
/// A shield towers break before its time is up is gone: the bar goes, VaultBreak plays, and it moves at its own speed again
/// </summary>
public class GildebloonShieldBrokenTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        yield return SpawnGildebloon(50_000);
        var boss = CurrentBoss;
        // Its arrival matters more than VaultBreak, which would wait for it
        yield return WaitForEachFrame(() => GildebloonLook.LastAnimation == "Spawn", "Its arrival", 5);
        yield return WaitForEachFrame(() => GildebloonLook.CurrentAnimation != "Spawn", "The end of its arrival", 10);
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => GildebloonBrain.Armour(boss) > 0, "The skull's shield", 10);
        var shield = GildebloonBrain.Armour(boss);
        yield return new WaitForSecondsRealtime(0.3f);
        AssertEquals(GildebloonBrain.Armour(boss), shield, "The shield before it is hit");

        Hurt(boss, shield / 2);
        yield return new WaitForSecondsRealtime(0.2f);
        Log($"half its shield: {GildebloonBrain.Armour(boss)} of {shield}, bar {GildebloonBrain.ShieldLeft:0.00}");
        Assert(Math.Abs(GildebloonBrain.ShieldLeft - 0.5f) < 0.05f, $"The bar shows half a shield: {GildebloonBrain.ShieldLeft:0.00}");

        Hurt(boss, shield);
        yield return WaitForEachFrame(() => GildebloonLook.LastAnimation == "VaultBreak", "VaultBreak, after the Repossession", 6);
        AssertEquals(GildebloonBrain.Armour(boss), 0f, "The shield once it is broken");
        AssertEquals((GildebloonBrain.ShieldLeft, GildebloonBrain.ShieldSecondsLeft), (0f, 0f), "What the bar shows");

        yield return new WaitForSecondsRealtime(0.3f);
        var (from, frames) = (boss.DistanceTraveled, InGame.instance.bridge.Simulation.time.elapsed);
        yield return new WaitForSecondsRealtime(1);
        var speed = (boss.DistanceTraveled - from) / Math.Max(1, InGame.instance.bridge.Simulation.time.elapsed - frames);
        Log($"speed {speed:0.0000} per frame, its own {boss.bloonModel.speedFrames:0.0000}");
        Assert(!boss.IsDestroyed && speed > 0, "It walks on");
        yield return ToMainMenu();
    }
}

/// <summary>
/// A Repossession takes only what is in its reach, and a seized tower that goes away takes its padlock with it
/// </summary>
public class GildebloonReachTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        yield return SpawnGildebloon(0);
        var bridge = InGame.instance.bridge;
        var boss = CurrentBoss;
        boss.SetPath(boss.path, 500, true);
        yield return new WaitForSecondsRealtime(0.3f);
        var match = InGame.instance.GetGameModel();
        for (var i = 0; i < 12; i++)
            CreateTowerAt(bridge, new Vector2(boss.Position.X - 90 + i % 4 * 50, boss.Position.Y - 60 + i / 4 * 60), match.GetTowerFromId("DartMonkey"), costOverride: 0);
        yield return WaitFor(() => bridge.Simulation.towerManager.GetTowersByBaseId("DartMonkey").ToList().Count == 12, "Twelve monkeys", 10);
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => GildebloonBrain.FrozenCount > 0, "Monkeys frozen", 5);

        var held = GildebloonBrain.SeizedNow().Select(entry => entry.Tower.Pointer).ToHashSet();
        var radius = GildebloonBrain.SeizeRadiusFor(1);
        var free = 0;
        foreach (var tower in bridge.Simulation.towerManager.GetTowersByBaseId("DartMonkey").ToList())
        {
            var distance = Vector2.Distance(new Vector2(tower.Position.X, tower.Position.Y), new Vector2(boss.Position.X, boss.Position.Y));
            var seized = held.Contains(tower.Pointer);
            Log($"a monkey {distance:0} away: {(seized ? "frozen" : "free")}");
            if (!seized) free++;
            // a monkey at the very edge can go either way
            if (Math.Abs(distance - radius) < 12) continue;
            AssertEquals(seized, distance < radius, $"Whether a monkey {distance:0} away is frozen, with a reach of {radius}");
            AssertEquals(tower.IsAttackingDisabled, seized, $"Whether a monkey {distance:0} away can't attack");
        }
        Assert(free > 0 && held.Count > 0, $"Some are in reach and some not: {held.Count} frozen, {free} free");

        yield return WaitFor(() => GildebloonSeizeLook.PadlockCount == held.Count, "A padlock each", 2);
        GildebloonBrain.SeizedNow()[0].Tower.Destroy();
        yield return WaitFor(() => GildebloonSeizeLook.PadlockCount == held.Count - 1, "The padlock of the one that is gone", 2);
        yield return WaitFor(() => GildebloonBrain.FrozenCount == 0, "The others going free", 10);
        yield return new WaitForSecondsRealtime(0.2f);
        AssertEquals(GildebloonSeizeLook.PadlockCount, 0, "Padlocks once all are free");
        AssertEquals(HookErrors(BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>(), "OnTick"), 0, "Failures in its tick");
        yield return ToMainMenu();
    }
}

/// <summary>
/// The damage of Tarnish and of the guard against cash towers (#61): a hit of an acid tower does
/// <see cref="Gildebloon.AcidDamage"/> times its damage to Gildebloon, one of a tower that makes cash
/// <see cref="Gildebloon.CashTowerDamage"/>, another tower's what it says. On every projectile that has one of them the
/// game is told to use its modifiers, without which it skips them.
/// </summary>
[FullSuiteOnly("three games, a tower's hits in each")]
public class GildebloonTowerDamageTest : GildebloonTest
{
    private const int Damage = 100;

    protected override IEnumerator RunOn()
    {
        var checkedModels = false;
        foreach (var (name, factor) in new[] {("Alchemist", Gildebloon.AcidDamage), ("EngineerMonkey-004", Gildebloon.CashTowerDamage), ("DartMonkey", 1f)})
        {
            yield return SpawnGildebloon(0, health: 5);
            var match = InGame.instance.GetGameModel();
            if (!checkedModels) CheckModels(match);
            checkedModels = true;

            var boss = CurrentBoss;
            boss.SetPath(boss.path, 500, true);
            yield return new WaitForSecondsRealtime(0.3f);
            // the match's own model, which the game builds the tower from
            var model = match.GetTowerFromId(name);
            foreach (var damage in model.GetDescendants<Il2CppAssets.Scripts.Models.Towers.Projectiles.Behaviors.DamageModel>().ToList())
            {
                damage.damage = Damage;
                damage.immuneBloonProperties = Il2Cpp.BloonProperties.None;
            }

            var health = boss.health;
            CreateTowerAt(InGame.instance.bridge, new Vector2(boss.Position.X + 20, boss.Position.Y + 10), model, costOverride: 0);
            yield return WaitForEachFrame(() => boss.health < health, $"A hit of the {name}", 20);
            Log($"a {Damage}-damage hit of the {name}: {health - boss.health}");
            AssertEquals(health - boss.health, (int) (Damage * factor), $"What a {Damage}-damage hit of the {name} does");
            yield return ToMainMenu();
        }
    }

    private void CheckModels(Il2CppAssets.Scripts.Models.GameModel match)
    {
        var (tarnished, guarded) = (0, 0);
        foreach (var tower in match.towers)
        {
            foreach (var projectile in tower.GetDescendants<Il2CppAssets.Scripts.Models.Towers.Projectiles.ProjectileModel>().ToList())
            {
                var names = projectile.GetBehaviors<Il2CppAssets.Scripts.Models.Towers.Projectiles.Behaviors.DamageModifierForTagModel>()
                    .Select(modifier => modifier.name).ToList();
                var tarnish = names.Any(name => name.EndsWith(Gildebloon.Tarnish));
                var guard = names.Any(name => name.EndsWith(Gildebloon.CashResistance));
                if (tarnish) tarnished++;
                if (guard) guarded++;
                if (tarnish || guard) Assert(projectile.hasDamageModifiers, $"The game uses the damage modifiers of {tower.name}'s {projectile.id}");
            }
        }

        Log($"projectiles with Tarnish {tarnished}, with the guard {guarded}");
        Assert(tarnished > 0 && guarded > 0, "Projectiles with Tarnish and with the guard");
    }
}

/// <summary>
/// The shield is the same share of its health whatever the challenge sets the bosses' health to: at the most with a lot of
/// cash, and less with little
/// </summary>
[FullSuiteOnly("brings four Gildebloons to a skull")]
public class GildebloonShieldHealthTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        foreach (var (health, elite) in new[] {(0.5f, false), (2f, false), (5f, true), (30f, false)})
        {
            yield return SpawnGildebloon(1_000_000, elite, health);
            var boss = CurrentBoss;
            var skulls = elite ? Gildebloon.EliteSkulls : Gildebloon.Skulls;
            var full = (float) boss.bloonModel.maxHealth;
            boss.SetHealth((int) (full * (skulls[0] - 0.01f)));
            yield return WaitForEachFrame(() => GildebloonBrain.Armour(boss) > 0, "The shield of the first skull", 10);
            var most = elite ? GildebloonBrain.EliteSkullShield : GildebloonBrain.SkullShield;
            Log($"health x{health}: {full}, shield {GildebloonBrain.Armour(boss)}");
            Assert(Math.Abs(GildebloonBrain.Armour(boss) / full - most) < 0.002, $"Health x{health}: a rich player's shield is {most:P0} of it: {GildebloonBrain.Armour(boss)} of {full}");

            // The second skull with the first one's shield still up
            InGame.instance.bridge.SetCash(4000, -1);
            // Once with a match that was continued, where the brain finds the shield on the boss
            if (health == 2)
            {
                var state = GildebloonBrain.Save();
                GildebloonBrain.Reset();
                GildebloonBrain.Resume(state);
                yield return WaitForEachFrame(() => GildebloonBrain.Active, "Gildebloon taken over", 5);
            }
            var (before, stolen) = (GildebloonBrain.Armour(boss), GildebloonBrain.TotalStolen);
            yield return new WaitForSecondsRealtime(3.5f);
            boss.SetHealth((int) (full * (skulls[1] - 0.01f)));
            var banners = GildebloonHud.Repossessions;
            yield return WaitForEachFrame(() => GildebloonHud.Repossessions > banners, "The second skull", 10);
            var added = (GildebloonBrain.Armour(boss) - before) / full;
            Log($"health x{health}: {GildebloonBrain.TotalStolen - stolen} taken since, {added:0.0000} of its health more shield");
            Assert(added > 0 && added < most, $"Health x{health}: a little cash gives a little more shield: {added:0.0000}");
            poor.Add(added / (elite ? GildebloonBrain.EliteSkullShare * GildebloonBrain.EliteShieldPerCash[0] / Gildebloon.EliteHealth[0]
                : GildebloonBrain.SkullShare * GildebloonBrain.ShieldPerCash[0] / Gildebloon.Health[0]) / 4000);
            yield return ToMainMenu();
        }
        // As rich as a player can be, with much health at Elite: more than fits in the game's numbers, if it weren't capped
        yield return SpawnGildebloon(999_999_999, true, 30);
        var rich = CurrentBoss;
        rich.SetHealth((int) (rich.bloonModel.maxHealth * (Gildebloon.EliteSkulls[0] - 0.01f)));
        yield return WaitForEachFrame(() => GildebloonHud.Repossessions > 0 && GildebloonBrain.Armour(rich) > 0, "The shield of the richest player", 10);
        Assert(Math.Abs(GildebloonBrain.Armour(rich) / rich.bloonModel.maxHealth - GildebloonBrain.EliteSkullShield) < 0.002, $"The richest player's shield: {GildebloonBrain.Armour(rich)} of {rich.bloonModel.maxHealth}");
        yield return ToMainMenu();

        // the Tolls since then took a little of the 4000
        foreach (var share in poor) Assert(share > 0.85 && share < 1.01, $"A dollar gives the same share of its health at every setting: {string.Join(", ", poor.Select(p => $"{p:0.00}"))}");
    }

    private readonly System.Collections.Generic.List<double> poor = new();
}
