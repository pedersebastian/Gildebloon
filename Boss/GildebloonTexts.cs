using BTD_Mod_Helper.Api;
using BTD_Mod_Helper.Extensions;
using CustomBossChallenge.Api;

namespace GildebloonMod;

/// <summary>
/// The texts of Gildebloon (#25) as a boss mod keeps its own (#372): registered as Mod Helper localization keys of the mod
/// they belong to, in the mod's own Localization/ files. Menus/Texts.cs holds CBC's own texts, and keeps no boss's.
/// </summary>
internal static class GildebloonTexts
{
    private static string Key(string name, string english) => ModContent.Localize<ModMain>(name, english);

    /// <summary>
    /// A text as it goes on screen: in the player's language, and shaped for Arabic, which CBC's own <c>.T()</c> only
    /// does for CBC's keys
    /// </summary>
    public static string Shown(this string key, params object[] args) =>
        string.Format(CbcText.Shape(key.Localize()), args);

    /// <summary>A text in the player's language for what CBC shows, which shapes it for Arabic itself</summary>
    public static string Told(this string key, params object[] args) => string.Format(key.Localize(), args);

    public static readonly string GildebloonRepossessionTitle = Key(nameof(GildebloonRepossessionTitle), "Repossession!");
    public static readonly string GildebloonTowerFrozen = Key(nameof(GildebloonTowerFrozen), "1 tower frozen for {0} s");
    public static readonly string GildebloonTowersFrozen = Key(nameof(GildebloonTowersFrozen), "{0} towers frozen for {1} s");
    public static readonly string GildebloonFarmLocked = Key(nameof(GildebloonFarmLocked), "1 Banana Farm locked for {0} s");
    public static readonly string GildebloonFarmsLocked = Key(nameof(GildebloonFarmsLocked), "{0} Banana Farms locked for {1} s");
    public static readonly string GildebloonSeizedFor = Key(nameof(GildebloonSeizedFor), "Repossessed: {0} s");

    /// <summary>Every text, for tests</summary>
    public static readonly string[] All =
    [
        GildebloonRepossessionTitle, GildebloonTowerFrozen, GildebloonTowersFrozen, GildebloonFarmLocked, GildebloonFarmsLocked, GildebloonSeizedFor
    ];
}
