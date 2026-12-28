using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using BTD_Mod_Helper;
using Il2CppAssets.Scripts.Simulation.Bloons;
using Il2CppAssets.Scripts.Simulation.Towers;

namespace GildebloonMod;

/// <summary>
/// What Gildebloon does that the game's boss behaviours can't (#25), run once per simulation frame while it is alive:
/// <list type="bullet">
/// <item><b>Toll</b>: every few seconds it steals a share of the player's cash into its Vault.</item>
/// <item><b>Interest</b> (Elite, not in CHIMPS): the Vault grows while nothing hits it.</item>
/// <item><b>Repossession</b>: at each skull it seizes a bigger share of the cash, which becomes a gold shield
/// (armour) for a few seconds, while it moves at half speed; the towers near it stop attacking for a moment, and the
/// Banana Farms near it stop making money for a while and can't be sold.</item>
/// <item><b>Tax Collectors</b> that leak steal cash instead of lives.</item>
/// <item><b>Payout</b>: when it is beaten the player gets the Vault back, with a fifth more outside CHIMPS.</item>
/// </list>
/// When it does each is said to CBC once a match (<see cref="Plan"/>). Everything is timed in simulation frames, so fast
/// forward plays out the same. What CBC takes from the cash doesn't count as cash spent for Least Cash.
/// </summary>
public static class GildebloonBrain
{
    /// <summary>Seconds between thefts</summary>
    public const int TollSeconds = 6;

    /// <summary>
    /// The share of the cash each theft takes: a share of what the player has, with no cap, so sitting on cash costs
    /// (2026-11-21: the old caps, $150 a theft at tier 1, took 0.15 % of $100,000). It all comes back, a fifth more, as
    /// the Payout when it is beaten.
    /// </summary>
    public const double TollShare = 0.02;

    public const double EliteTollShare = 0.04;

    /// <summary>
    /// The Vault's shield is at most this share of the boss's health: with no cap on what it takes, a shield of what it
    /// took could make it unbeatable for a player with a lot of cash
    /// </summary>
    public const double ShieldCapShare = 0.5;

    /// <summary>
    /// The shield comes only at a skull, from the cash it seizes there, at most this share of its health; it lasts
    /// <see cref="ShieldSeconds"/> and while it is up Gildebloon moves at <see cref="ShieldedSpeed"/>. A shield from every
    /// Toll (2026-11-22) was rebuilt faster than a farming player's towers could break it: tier 3 stood at 195,001 of
    /// 200,000 with 8,000 shield every 6 s. Now it always gets on between skulls, and the shield is a short race.
    /// </summary>
    public const double SkullShield = 0.1;

    public const double EliteSkullShield = 0.15;

    /// <summary>How long the shield lasts if it isn't broken first, from when the skull's invulnerability ends</summary>
    public const float ShieldSeconds = 8;

    public const float EliteShieldSeconds = 10;

    /// <summary>How fast it moves while the shield is up, of its own speed: time to break it</summary>
    public const float ShieldedSpeed = 0.5f;

    /// <summary>
    /// Shield per stolen dollar, per tier 1-5. The boss's health grows faster from tier to tier than a player's cash
    /// (tier 1 has 12,000 health at about round 40 with some $20,000; tier 5 has 1.9 million at about round 120 with some
    /// $650,000), so with one dollar a point the Vault was 40 % of its health at tier 1 and 1 % at tier 5 (2026-11-22).
    /// These keep a theft of the same share of the cash about the same share of its health at every tier.
    /// </summary>
    internal static readonly double[] ShieldPerCash = [1, 1.4, 2.4, 2.7, 4.9];

    internal static readonly double[] EliteShieldPerCash = [1.5, 3.3, 8.2, 17, 34];

    /// <summary>Shield per stolen dollar for a tier; tiers past 5 are made from tier 5 and get its</summary>
    public static double ShieldPerCashFor(bool elite, int tier)
    {
        var table = elite ? EliteShieldPerCash : ShieldPerCash;
        return table[Math.Clamp(tier, 1, table.Length) - 1];
    }

    /// <summary>Elite's Vault grows by this share each second it isn't hit for <see cref="InterestQuietSeconds"/></summary>
    public const double InterestShare = 0.01;

    public const int InterestQuietSeconds = 2;

    /// <summary>The Payout outside CHIMPS; in CHIMPS the player only gets the stolen cash back</summary>
    public const double PayoutFactor = 1.2;

    /// <summary>A Tax Collector that leaks takes a share of the player's cash, the bigger the bloon the more
    /// (<see cref="Gildebloon.CollectorKinds"/>); this if it is none of those</summary>
    public const double CollectorShare = 0.05;

    /// <summary>How far from Gildebloon towers are seized at a skull, per tier 1-5</summary>
    internal static readonly float[] SeizeRadii = [50, 55, 60, 65, 70];

    /// <summary>How far from Gildebloon towers are seized at a skull</summary>
    public static float SeizeRadiusFor(int tier) => SeizeRadii[Math.Clamp(tier, 1, SeizeRadii.Length) - 1];

    /// <summary>How long Banana Farms near it are seized at a skull</summary>
    public const int SeizeSeconds = 12;

    /// <summary>How long the other towers near it stop attacking at a skull</summary>
    public const int FreezeSeconds = 3;

    /// <summary>At a skull it takes this share of the cash, with no cap</summary>
    public const double SkullShare = 0.1;

    public const double EliteSkullShare = 0.15;

    /// <summary>The armour layer that was its shield before CBC 2.19.0 had one; a game saved then can still have it</summary>
    internal const string OldShieldLayer = "GildeVault";

    public const string FarmBaseId = "BananaFarm";

    private sealed class Vault
    {
        public string BossId = "";
        public int Tier;
        public double Stolen;

        /// <summary>Runs until the next Toll, which CBC counts too (<see cref="Plan"/>): for the HUD</summary>
        public readonly BossTimer NextToll = new();

        /// <summary>Started over by every hit; Interest comes only once it is due</summary>
        public readonly BossTimer Quiet = new();

        /// <summary>The shield, the most it has been and the seconds it has left, as they were last frame</summary>
        public float Shield, ShieldMax, ShieldSeconds;

        /// <summary>The frame of the last Repossession: two skulls passed at once are one</summary>
        public long RepossessedAt = -1;
    }

    /// <summary>How many times Gildebloon dashed this match, for tests</summary>
    public static int Dashes { get; private set; }

    private static Vault? vault;

    /// <summary>The simulation frame last run, for the HUD, which asks between frames</summary>
    private static long lastFrame;

    /// <summary>The towers it holds now and for how long. CBC does the freezing (<see cref="Hold"/>)</summary>
    private static readonly List<(Tower Tower, BossTimer Time, bool Farm)> Seized = new();

    /// <summary>
    /// How many frames at a time CBC is asked to hold a seized tower. CBC lets go only when the time is up or the match ends,
    /// but the towers go free as soon as Gildebloon is beaten, so the hold is short and made longer every frame.
    /// </summary>
    private const int HoldFrames = 2;

    /// <summary>Whether the shield is up; for the look</summary>
    public static bool Shielded => vault is {Shield: > 0};

    /// <summary>How much of the shield is left, 0-1, or 0 without one; for the HUD</summary>
    public static float ShieldLeft => vault is {ShieldMax: > 0} current ? Math.Clamp(current.Shield / current.ShieldMax, 0, 1) : 0;

    /// <summary>The seconds until the shield goes, or 0; for the HUD</summary>
    public static float ShieldSecondsLeft => vault is {Shield: > 0} current ? current.ShieldSeconds : 0;

    /// <summary>How far it is to the next Toll, 1 right after one and 0 as it comes; 0 without a Gildebloon. For the HUD</summary>
    public static float TollLeft => vault is { } current ? Math.Clamp(current.NextToll.SecondsLeft(lastFrame) / TollSeconds, 0, 1) : 0;

    /// <summary>What the Gildebloon alive has stolen and not paid back yet, or 0</summary>
    public static double Stolen => vault?.Stolen ?? 0;

    /// <summary>Whether a Gildebloon is alive and being run</summary>
    public static bool Active => vault != null;

    /// <summary>What the last Gildebloon paid back when it was beaten, for the HUD and tests</summary>
    public static double LastPayout { get; private set; }

    /// <summary>What Gildebloon and its Tax Collectors have stolen this match, for tests</summary>
    public static double TotalStolen { get; private set; }

    /// <summary>How many Banana Farms are seized now</summary>
    public static int SeizedCount => Seized.Count(entry => entry.Farm);

    /// <summary>How many other towers can't attack now, after a skull</summary>
    public static int FrozenCount => Seized.Count(entry => !entry.Farm);

    /// <summary>
    /// A Repossession at a skull: the cash it seized, how many towers it froze for <see cref="FreezeSeconds"/> and
    /// how many Banana Farms it locked for <see cref="SeizeSeconds"/>, how far it reached, and the boss
    /// </summary>
    public sealed record Repossession(double Cash, int Frozen, int Farms, float Radius, Bloon Boss);

    /// <summary>A Gildebloon reached a skull; the HUD and the map show it</summary>
    public static event Action<Repossession>? Repossessed;

    /// <summary>The towers seized now, the seconds they have left, and whether each is a Banana Farm</summary>
    public static List<(Tower Tower, float SecondsLeft, bool Farm)> SeizedNow() =>
        Seized.Select(entry => (entry.Tower, entry.Time.SecondsLeft(lastFrame), entry.Farm)).ToList();

    /// <summary>A Gildebloon took cash, or paid it back (a negative amount); the HUD shows it</summary>
    public static event Action<double>? CashTaken;

    /// <summary>Elite's Interest went into the Vault, with how much</summary>
    public static event Action<double>? InterestAdded;

    /// <summary>The Vault a retry or a continued game brought back, until its boss is seen again</summary>
    private static (int Tier, double Stolen)? resumed;

    /// <summary>
    /// What CBC keeps with each round, since the game's own save has none of it: the tier whose Vault it is, what is in
    /// the Vault, and what has been stolen in the match. Null with nothing stolen.
    /// </summary>
    public static string? Save()
    {
        var (tier, stolen) = vault != null ? (vault.Tier, vault.Stolen) : resumed ?? (0, 0);
        return tier == 0 && TotalStolen <= 0 ? null : FormattableString.Invariant($"1|{tier}|{stolen}|{TotalStolen}");
    }

    /// <summary>Takes back what <see cref="Save"/> gave; anything else is ignored</summary>
    public static void Resume(string? state)
    {
        var parts = state?.Split('|');
        if (parts is not ["1", _, _, _] ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var tier) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var stolen) ||
            !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var total)) return;

        resumed = tier > 0 && stolen >= 0 ? (tier, stolen) : null;
        TotalStolen = total;
    }

    /// <summary>Forgets the last match; a new or restarted match starts here. CBC lets the seized towers go itself</summary>
    public static void Reset()
    {
        Seized.Clear();
        vault = null;
        resumed = null;
        LastPayout = 0;
        TotalStolen = 0;
        Dashes = 0;
    }

    /// <summary>What it does when, for a new match. CBC does these after <see cref="Tick"/>, while it is alive.</summary>
    public static void Plan(BossAbilities abilities) => abilities
        // The rest is longer than the time the hits are counted over, so the hits of one dash don't make the next
        .WhenHurt(Gildebloon.SkittishShare, Gildebloon.SkittishSeconds, Gildebloon.DashCooldownSeconds, Skittish)
        .Every(TollSeconds, Toll)
        .Every(1, Interest)
        .WhenShieldBroken(boss => boss.ResetSpeed())
        // After the dash: a big hit can do both, and the towers seized are the ones near where it dashed to
        .AtEachSkull(boss => boss.After(0, Repossess));

    /// <summary>Runs one simulation frame</summary>
    public static void Tick(BossTickContext context)
    {
        if (context.Sim == null) return;
        lastFrame = context.Frame;

        if (context.OwnBoss is not { } boss)
        {
            if (vault != null) Gone(context);
            return;
        }

        if (vault == null || vault.BossId != boss.bloonModel.id) vault = Start(context, boss);
        Hold(context);

        // Anything that took health or shield counts as a hit, but not a shield whose time is up
        var shield = context.Shield;
        if (context.HealthLost > 0 || context.ShieldBroken || shield > 0 && shield < vault.Shield)
        {
            vault.Quiet.Start(context.Frame, InterestQuietSeconds);
        }
        SeeShield(context, vault);
    }

    /// <summary>Notes the shield for the HUD and the look, which ask between frames</summary>
    private static void SeeShield(BossContext context, Vault current) =>
        (current.Shield, current.ShieldMax, current.ShieldSeconds) = (context.Shield, context.MaxShield, context.ShieldSecondsLeft);

    private static void Toll(BossContext context)
    {
        if (vault is not { } current) return;
        current.NextToll.Start(context.Frame, TollSeconds);
        Steal(context, current, context.Elite ? EliteTollShare : TollShare);
    }

    /// <summary>Not in CHIMPS, where the Payout is only what it took: Interest there would be cash from nothing (#3)</summary>
    private static void Interest(BossContext context)
    {
        if (vault is not {Stolen: > 0} current || !context.Elite || context.IsChimps || !current.Quiet.IsDue(context.Frame)) return;
        var interest = Math.Floor(current.Stolen * InterestShare);
        current.Stolen += interest;
        if (interest > 0) Tell(InterestAdded, interest);
    }

    /// <summary>
    /// Skittish: losing <see cref="Gildebloon.SkittishShare"/> of its health within <see cref="Gildebloon.SkittishSeconds"/>
    /// makes it dash <see cref="Gildebloon.DashDistance"/> ahead along the track, and never out of the exit (#46)
    /// </summary>
    private static void Skittish(BossContext context)
    {
        if (context.DistanceToExit - Gildebloon.DashStopsBefore < Gildebloon.ShortestDash) return;
        if (context.Dash(Gildebloon.DashDistance, Gildebloon.DashStopsBefore) > 0) Dashes++;
    }

    /// <summary>What it does at a skull: takes cash, puts on a shield made of it and seizes the towers near it</summary>
    private static void Repossess(BossContext context)
    {
        if (vault is not { } current || context.OwnBoss is not { } boss || !context.IsAlive || current.RepossessedAt == context.Frame) return;
        current.RepossessedAt = context.Frame;

        var taken = Steal(context, current, context.Elite ? EliteSkullShare : SkullShare);
        PutShield(context, boss, current, taken);
        var radius = SeizeRadiusFor(current.Tier);
        var (frozen, farms) = Seize(context, boss, radius);
        Tell(Repossessed, new Repossession(taken, frozen, farms, radius, boss));
    }

    private static Vault Start(BossTickContext context, Bloon boss)
    {
        var id = boss.bloonModel.id;
        var tier = Gildebloon.TierOf(id);
        DropOldShield(boss);
        // A boss brought back by a retry or a continued game has the Vault that was saved with the round
        var stolen = resumed is { } saved && saved.Tier == tier ? saved.Stolen : 0;
        resumed = null;
        ModHelper.Msg<ModMain>($"{id} arrives");
        var started = new Vault {BossId = id, Tier = tier, Stolen = stolen};
        started.NextToll.Start(context.Frame, TollSeconds);
        started.Quiet.Start(context.Frame, InterestQuietSeconds);
        return started;
    }

    /// <summary>
    /// Takes away the shield of a game that was saved before CBC had one. CBC doesn't know it, so it would never run out; one
    /// of CBC's with a time isn't saved with the round either.
    /// </summary>
    private static void DropOldShield(Bloon boss)
    {
        if (boss.armour == null) return;
        var dropped = false;
        for (var i = boss.armour.Count; i > 0; i--)
        {
            var layer = boss.armour.Dequeue();
            if (layer.id == OldShieldLayer) dropped = true;
            else boss.armour.Enqueue(layer);
        }
        if (dropped) boss.UpdateArmourDamageState();
    }

    /// <summary>
    /// The Gildebloon being run is gone: beaten, it pays back what it stole; leaked, the game is over anyway
    /// </summary>
    private static void Gone(BossTickContext context)
    {
        var gone = vault!;
        vault = null;
        // No longer held, so CBC lets them go
        Seized.Clear();
        if (context.HighestDefeatedTier < gone.Tier || gone.Stolen <= 0) return;

        var payout = context.GiveCash(gone.Stolen * (context.IsChimps ? 1 : PayoutFactor));
        LastPayout = payout;
        Tell(CashTaken, -payout);
        ModHelper.Msg<ModMain>($"{gone.BossId} beaten: paid back ${payout} of ${gone.Stolen} stolen");
    }

    /// <summary>Takes a share of the player's cash into the Vault</summary>
    /// <returns>How much it was</returns>
    private static double Steal(BossContext context, Vault current, double share)
    {
        var taken = context.TakeCash(context.Cash * share);
        if (taken <= 0) return 0;
        current.Stolen += taken;
        TotalStolen += taken;
        Tell(CashTaken, taken);
        return taken;
    }

    /// <summary>
    /// Tells the screen something happened. What shows it must never stop the simulation (2026-11-22: a cast that
    /// failed in the HUD broke off every Toll), so a failure is logged once and left
    /// </summary>
    private static void Tell<T>(Action<T>? listeners, T what)
    {
        if (listeners == null) return;
        foreach (var listener in listeners.GetInvocationList())
        {
            try
            {
                ((Action<T>) listener)(what);
            }
            catch (Exception e)
            {
                if (toldFailure) continue;
                toldFailure = true;
                ModHelper.Warning<ModMain>($"Showing Gildebloon's {typeof(T).Name} failed: {e}");
            }
        }
    }

    private static bool toldFailure;

    /// <summary>A Tax Collector leaked: it takes a share of the cash, into the Vault if Gildebloon is still alive</summary>
    public static void CollectorLeaked(OwnedBloonContext context)
    {
        var share = Gildebloon.CollectorKind(context.Bloon.bloonModel.id)?.Share ?? CollectorShare;
        var amount = context.TakeCash(context.Cash * share);
        if (amount <= 0) return;

        TotalStolen += amount;
        Tell(CashTaken, amount);
        if (vault != null && context.CurrentBoss != null) vault.Stolen += amount;
        ModHelper.Msg<ModMain>($"A Tax Collector leaked and took ${amount}");
    }

    /// <summary>The most shield the Vault can hold on a boss: <see cref="ShieldCapShare"/> of its health</summary>
    public static int ShieldCap(Bloon boss) => (int) Math.Ceiling(boss.bloonModel.maxHealth * ShieldCapShare);

    /// <summary>
    /// Makes a shield of the cash it seized at a skull, and slows it down while the shield is up. What is left of the last one is
    /// part of it, and all of it lasts from now.
    /// </summary>
    private static void PutShield(BossContext context, Bloon boss, Vault current, double cash)
    {
        // A dollar gives the same share of its health at every Boss Health setting
        var amount = Math.Round(cash * ShieldPerCashFor(context.Elite, current.Tier) * context.BossHealthSetting);
        var added = Math.Min(amount, Math.Ceiling(context.MaxHealth * (context.Elite ? EliteSkullShield : SkullShield)));
        var before = context.Shield;
        var shield = (float) Math.Min(before + added, Math.Max(before, ShieldCap(boss)));
        if (shield <= 0) return;

        // counted from when it can be hurt again, after the skull's moment of invulnerability
        var seconds = Gildebloon.SkullSeconds + (context.Elite ? EliteShieldSeconds : ShieldSeconds);
        // Put on anew rather than added to, so the time and the bar start over also when a skull gives no more shield
        context.RemoveShield();
        context.AddShield(shield, seconds);
        context.SetSpeed(ShieldedSpeed, seconds);
        SeeShield(context, current);
    }

    /// <summary>Seizes the towers near the boss</summary>
    /// <returns>How many towers it froze, and how many Banana Farms it locked</returns>
    private static (int Frozen, int Farms) Seize(BossContext context, Bloon boss, float radius)
    {
        var farms = 0;
        var others = 0;
        foreach (var tower in context.TowersNear(boss, radius))
        {
            // One it holds already goes free when it would have
            if (Seized.Any(entry => entry.Tower.Pointer == tower.Pointer)) continue;

            var farm = tower.towerModel?.baseId == FarmBaseId;
            var time = new BossTimer();
            time.Start(context.Frame, farm ? SeizeSeconds : FreezeSeconds);
            Seized.Add((tower, time, farm));
            if (farm) farms++;
            else others++;
        }

        Hold(context);
        ModHelper.Msg<ModMain>($"{boss.bloonModel.id} reached a skull: {farms} Banana Farms seized, {others} towers frozen within {radius}");
        return (others, farms);
    }

    /// <summary>
    /// Keeps the seized towers from attacking, and the Banana Farms from being sold, for <see cref="HoldFrames"/> more, and
    /// drops the ones whose time is up. Called every frame while Gildebloon is alive.
    /// </summary>
    private static void Hold(BossContext context)
    {
        for (var i = Seized.Count - 1; i >= 0; i--)
        {
            var (tower, time, farm) = Seized[i];
            if (time.IsDue(context.Frame))
            {
                Seized.RemoveAt(i);
                continue;
            }

            var seconds = Math.Min(HoldFrames, time.DueFrame - context.Frame) / (float) BossTimer.FramesPerSecond;
            context.Freeze(tower, seconds);
            if (farm) context.LockSelling(tower, seconds);
        }
    }
}
