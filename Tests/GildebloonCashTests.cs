using System;
using System.Collections;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using Il2CppTMPro;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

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
/// shield comes only at a skull). The amount in the Vault lights up green as it comes, and goes back to its own color.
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

            // At normal speed Interest is a second apart, longer than the light
            bridge.SetFastForward(false);
            var amount = GildebloonHud.Panel!.transform.Find("Amount").GetComponent<TMP_Text>();
            var shown = GildebloonHud.InterestShown;
            yield return WaitForEachFrame(() => GildebloonHud.InterestShown > shown, "The Vault showing the Interest", 10);
            yield return WaitForEachFrame(() => amount.color.g > amount.color.r, "The amount green", 0.4f);
            yield return WaitForEachFrame(() => amount.color.r >= 0.99f && amount.color.g < amount.color.r, "The amount in its own color again", 1.5f);
        }
        finally
        {
            GildebloonBrain.InterestAdded -= Added;
        }
        yield return ToMainMenu();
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
/// Elite's own shares: a Toll of 4 %, a skull of 15 %, which gives a bigger shield that lasts longer
/// </summary>
public class GildebloonEliteTheftTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        var taken = new System.Collections.Generic.List<double>();
        GildebloonBrain.Repossession? repossession = null;
        void Took(double amount) => taken.Add(amount);
        void Seized(GildebloonBrain.Repossession what) => repossession = what;
        GildebloonBrain.CashTaken += Took;
        GildebloonBrain.Repossessed += Seized;
        try
        {
            yield return SpawnGildebloon(20_000, elite: true);
            var bridge = InGame.instance.bridge;
            var boss = CurrentBoss;
            var cash = bridge.GetCash(-1);
            yield return WaitForEachFrame(() => taken.Count > 0, "A Toll", 10);
            AssertEquals(taken[0], Math.Floor(cash * GildebloonBrain.EliteTollShare), $"Elite's Toll of ${cash}");

            cash = bridge.GetCash(-1);
            boss.SetHealth((int) (boss.bloonModel.maxHealth * (Gildebloon.EliteSkulls[0] - 0.01f)));
            yield return WaitForEachFrame(() => repossession != null, "A Repossession", 5);
            var shield = GildebloonBrain.Armour(boss);
            var most = Math.Ceiling(boss.bloonModel.maxHealth * GildebloonBrain.EliteSkullShield);
            var expected = Math.Min(Math.Round(repossession!.Cash * GildebloonBrain.ShieldPerCashFor(true, 1)), most);
            Log($"skull: ${repossession.Cash} of ${cash}, shield {shield} (at most {most}), {GildebloonBrain.ShieldSecondsLeft:0.0} s");
            AssertEquals(repossession.Cash, Math.Floor(cash * GildebloonBrain.EliteSkullShare), "What Elite takes at a skull");
            Assert(Math.Abs(shield - expected) <= 1, $"Elite's shield {shield}, expected {expected}");
            const float full = GildebloonBrain.EliteShieldSeconds + Gildebloon.SkullSeconds;
            Assert(GildebloonBrain.ShieldSecondsLeft > full - 1 && GildebloonBrain.ShieldSecondsLeft <= full + 0.05f,
                $"The skull and Elite's shield last {full} s: {GildebloonBrain.ShieldSecondsLeft:0.0} left");
        }
        finally
        {
            GildebloonBrain.CashTaken -= Took;
            GildebloonBrain.Repossessed -= Seized;
        }
        yield return ToMainMenu();
    }
}

/// <summary>
/// With no cash there is nothing to take: no Toll, no shield at a skull and nothing for a Tax Collector, and nothing fails.
/// With cash, what a Tax Collector takes while Gildebloon is on the map goes into its Vault.
/// </summary>
public class GildebloonBrokePlayerTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        yield return SpawnGildebloon(0);
        var bridge = InGame.instance.bridge;
        var boss = CurrentBoss;
        AssertEquals(bridge.GetCash(-1), 0.0, "The player's cash");
        yield return new WaitForSecondsRealtime(GildebloonBrain.TollSeconds + 1);
        AssertEquals(GildebloonBrain.TotalStolen, 0.0, "Stolen by a Toll from no cash");

        var repossessions = GildebloonHud.Repossessions;
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitFor(() => GildebloonHud.Repossessions > repossessions, "The Repossession all the same", 5);
        AssertEquals((GildebloonBrain.Armour(boss), GildebloonBrain.TotalStolen), (0f, 0.0), "Shield and theft at a skull with no cash");
        yield return Leak();
        AssertEquals(GildebloonBrain.TotalStolen, 0.0, "Taken by a Tax Collector from no cash");
        AssertEquals(HookErrors(BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>(), "OnTick"), 0, "Failures in its tick");

        bridge.SetCash(10_000, -1);
        yield return null;
        var (cash, vault) = (bridge.GetCash(-1), GildebloonBrain.Stolen);
        yield return Leak();
        var gone = cash - bridge.GetCash(-1);
        Log($"${cash}: a Tax Collector and at most a Toll took ${gone}, vault ${vault} -> ${GildebloonBrain.Stolen}");
        Assert(gone >= Math.Floor(cash * 0.05) - 1, $"A Tax Collector took its share: {gone}");
        Assert(Math.Abs(GildebloonBrain.Stolen - vault - gone) < 1, "What was taken is in the Vault");
        yield return ToMainMenu();

        IEnumerator Leak()
        {
            InGame.instance.SpawnBloons(Gildebloon.CollectorId, 1, 0);
            yield return WaitForEachFrame(() => InGame.instance.GetBloons().Any(bloon => bloon.bloonModel.id == Gildebloon.CollectorId), "A Tax Collector", 5);
            foreach (var bloon in InGame.instance.GetBloons().Where(bloon => bloon.bloonModel.id == Gildebloon.CollectorId).ToList()) bloon.Leaked();
            yield return new WaitForSecondsRealtime(0.1f);
        }
    }
}
