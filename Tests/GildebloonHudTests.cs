using System;
using System.Collections;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using Il2CppTMPro;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;
using static GildebloonMod.OnScreen;

namespace GildebloonMod;

/// <summary>
/// The Vault's bar fills until the next Toll: it goes up with the game's time, is full as the Toll comes and starts over
/// </summary>
public class GildebloonTollBarTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        yield return SpawnGildebloon(50_000);
        yield return WaitFor(() => GildebloonHud.Panel != null, "The Vault", 10);
        var stolen = GildebloonBrain.TotalStolen;
        yield return WaitForEachFrame(() => GildebloonBrain.TotalStolen > stolen, "The first Toll", 15);
        yield return null;
        yield return null;
        var time = InGame.instance.bridge.Simulation.time;
        var start = time.elapsed;
        Assert(GildebloonHud.TollShown < 0.1f, $"The bar starts over after a Toll: {GildebloonHud.TollShown:0.00}");

        stolen = GildebloonBrain.TotalStolen;
        var (highest, last) = (0f, 0f);
        yield return WaitForEachFrame(() =>
        {
            if (GildebloonBrain.TotalStolen > stolen) return true;
            var shown = GildebloonHud.TollShown;
            Assert(shown >= last - 0.001f, $"The bar only goes up between Tolls: {last:0.00} -> {shown:0.00}");
            var passed = (time.elapsed - start) / (float) BossTimer.FramesPerSecond / GildebloonBrain.TollSeconds;
            Assert(Math.Abs(shown - passed) < 0.12f, $"The bar shows {shown:0.00} after {passed:0.00} of the time");
            (highest, last) = (Math.Max(highest, shown), shown);
            return false;
        }, "The second Toll", 15);
        Log($"the bar was at {highest:0.00} as the Toll came");
        Assert(highest > 0.93f, $"The bar is full as the Toll comes: {highest:0.00}");
        yield return ToMainMenu();
    }
}

/// <summary>
/// Several thefts at once (Tax Collectors leaking together): each amount at the cash can be read, none over another, the
/// newest at the top, and the Vault shows their sum. With as much cash as a player can have, they still fit on the screen.
/// </summary>
public class GildebloonCashPopsTest : GildebloonTest
{
    protected override IEnumerator RunOn()
    {
        foreach (var cash in new[] {5_000d, 999_999_999d})
        {
            yield return SpawnGildebloon(cash);
            yield return WaitFor(() => GildebloonHud.Panel != null, "The Vault", 10);
            // right after a Toll, so no other comes among them
            var before = GildebloonBrain.TotalStolen;
            yield return WaitForEachFrame(() => GildebloonBrain.TotalStolen > before, "A Toll", 15);
            yield return WaitFor(() => GildebloonHud.CashPops.Count == 0, "The Toll's amount going", 5);

            var kinds = Gildebloon.CollectorKinds;
            foreach (var kind in kinds) InGame.instance.SpawnBloons(kind.Id, 1, 0);
            yield return WaitFor(() => InGame.instance.GetBloons().Count(bloon => Gildebloon.IsCollector(bloon.bloonModel.id)) == kinds.Length, "The Tax Collectors", 8);
            before = GildebloonBrain.TotalStolen;
            foreach (var collector in InGame.instance.GetBloons().Where(bloon => Gildebloon.IsCollector(bloon.bloonModel.id)).ToList())
            {
                collector.Leaked();
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.25f);

            var pops = GildebloonHud.CashPops;
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            Log($"{pops.Count} amounts: {string.Join(", ", pops.Select(pop => $"{pop.text} at {InkRect(pop)}"))}");
            AssertEquals(pops.Count, kinds.Length, "Amounts at the cash");
            foreach (var pop in pops)
            {
                pop.ForceMeshUpdate();
                Assert(Inside(InkRect(pop), screen), $"{pop.text} is on the screen: {InkRect(pop)}");
                Assert(!pop.isTextTruncated && !pop.isTextOverflowing, $"{pop.text} is whole");
            }
            for (var i = 1; i < pops.Count; i++)
                Assert(InkRect(pops[i]).yMin > InkRect(pops[i - 1]).yMax, $"{pops[i].text}, the newer, is over {pops[i - 1].text}");

            var change = GildebloonHud.Panel!.transform.Find("Change").GetComponent<TMP_Text>();
            AssertEquals(change.text, "+" + GildebloonHud.Money(GildebloonBrain.TotalStolen - before), "The Vault shows what they took together");
            yield return Screenshot($"gildebloon-cash-pops-{cash:0}");
            yield return ToMainMenu();
        }
    }
}
