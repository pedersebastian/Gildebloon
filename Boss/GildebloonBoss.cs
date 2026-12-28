using BTD_Mod_Helper;
using BTD_Mod_Helper.Api.Enums;
using System.Collections.Generic;
using System.Linq;
using Il2CppAssets.Scripts.Data.Boss;
using Il2CppAssets.Scripts.Models;

namespace GildebloonMod;

/// <summary>
/// Gildebloon (#25) as a boss of the boss API (#363): it is the first boss that is added the way a boss mod adds one.
/// Its models are made by <see cref="Gildebloon"/>, since they are more than the host's with other numbers.
/// </summary>
public sealed class GildebloonBoss : ModCustomBoss
{
    public override string BossName => Gildebloon.Name;

    public override BossType Host => BossType.Bloonarius;

    public override int ApiVersion => CbcApi.Version;

    /// <summary>The first CBC release with the shield, the dash and the rest that the brain uses, as in thunderstore.toml</summary>
    public override string MinCbcVersion => "2.19.0";

    public override IReadOnlyList<int> TierHealth => Gildebloon.Health;

    public override IReadOnlyList<int> EliteTierHealth => Gildebloon.EliteHealth;

    public override IReadOnlyList<float> TierSpeed => Gildebloon.Speed;

    /// <summary>Its portrait from Images/, rendered by tools/blender/build-portraits.py (#25), or the Golden Bloon if it is missing</summary>
    internal static string PortraitFor(string name) => Portrait(name);

    private static string Portrait(string name) =>
        BTD_Mod_Helper.Api.ModContent.GetTextureGUID<ModMain>(name) is {Length: > 0} guid ? guid : VanillaSprites.GoldenBloonIcon;

    public override string? PortraitSprite(bool elite) => Portrait(elite ? "GildebloonElite" : "Gildebloon");

    public override string? HudIconSprite(bool elite) => Portrait("Gildebloon");

    /// <summary>It has no effects of the game's: the game's are hidden and it has its pile of money instead</summary>
    public override bool ShowMapLook(BossMapContext context)
    {
        GildebloonMapLook.Show(context.Map, context.Effects, context.TrackSuffix);
        return true;
    }

    public override void HideMapLook() => GildebloonMapLook.Hide();

    /// <summary>The banner and the coins, the look of the body and its helpers, the pile of money and the padlocks, each guarded on its own</summary>
    public override bool OnUpdate(BossFrameContext context)
    {
        Guard("banner", GildebloonHud.Update);
        Guard("look", () => GildebloonLook.Update(context.InMatch));
        Guard("pile of money", GildebloonMapLook.Update);
        Guard("Repossession", () => GildebloonSeizeLook.Update(context.InMatch));
        return GildebloonHud.Busy || GildebloonLook.Busy || GildebloonSeizeLook.Busy || GildebloonMapLook.Busy;
    }

    private static readonly HashSet<string> Failed = new();

    // One part's failure doesn't stop the others, and is logged once (#112)
    private static void Guard(string part, System.Action update)
    {
        try
        {
            update();
        }
        catch (System.Exception e)
        {
            if (Failed.Add(part)) ModHelper.Warning<ModMain>($"Gildebloon's {part} update failed: {e}");
        }
    }

    /// <summary>A bundle, mesh or texture loaded during a match crashes the game: the main menu is when it works</summary>
    public override void OnMainMenu() => GildebloonLook.Load();

    /// <summary>The file with its own rounds, Gold Rush, built into this mod</summary>
    public const string RoundsResource = "Gildebloon.gildebloon.json";

    public override string? RoundSetJson => ReadRounds();

    private static string? ReadRounds()
    {
        using var stream = typeof(GildebloonBoss).Assembly.GetManifestResourceStream(RoundsResource);
        if (stream == null) return null;
        using var reader = new System.IO.StreamReader(stream);
        return reader.ReadToEnd();
    }

    // It takes cash, freezes towers and locks farms: as hard as Lych, whose abilities take buffs away. Each skull is a
    // Repossession, a bigger share of the cash each time.
    public override double DifficultyWeight => 0.75;

    public override double SkullWeight => 0.2;

    public override int OwnSkulls => 4;

    public override string WebsiteLink => "https://github.com/pedersebastian/Gildebloon";

    // Made from Images/ and kept in CBC's web/public/bosses
    public override IReadOnlyList<string> WebsitePortraits => ["Gildebloon.webp", "GildebloonElite.webp"];

    public override string WebsiteColour => "#e8b923";

    public override int EliteOwnSkulls => 7;

    // What it does in a match is its brain's (#25), run through the boss API's hooks
    public override void OnMatchStart(BossMatchContext context)
    {
        GildebloonBrain.Reset();
        GildebloonBrain.Resume(context.ResumedState);
        GildebloonBrain.Plan(context.Abilities);
        GildebloonHud.SetUp(context);
        GildebloonLook.ClearAll();
    }

    public override string? SaveState(BossMatchContext context) => GildebloonBrain.Save();

    public override void OnMatchEnd(BossMatchContext context) => GildebloonBrain.Reset();

    public override void OnTick(BossTickContext context)
    {
        GildebloonBrain.Tick(context);
        Guard("Vault", () => GildebloonHud.FillPanel(context.Panel));
    }

    // The Tax Collectors: no boss skin, and a leak takes cash instead of lives
    public override IReadOnlyCollection<string> OwnedBloonIds => Gildebloon.CollectorKinds.Select(kind => kind.Id).ToArray();

    public override bool OnOwnedBloonLeaked(OwnedBloonContext context)
    {
        GildebloonBrain.CollectorLeaked(context);
        return true;
    }

    // Only its models: the game's own model and every custom match get them, with Gildebloon or without
    public override int AddToGameModel(GameModel gameModel) => Gildebloon.Register(gameModel);

    // Tarnish and the guard against cash change the towers of a match with Gildebloon in it, and of no other (#11)
    public override void ChangeMatchModel(BossModelContext context) => Gildebloon.ChangeMatch(context);
}
