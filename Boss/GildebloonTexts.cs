using BTD_Mod_Helper.Api;

namespace GildebloonMod;

/// <summary>
/// The texts of Gildebloon (#25) as a boss mod keeps its own (#372): registered as Mod Helper localization keys of the mod
/// they belong to, in the mod's own Localization/ files. Menus/Texts.cs holds CBC's own texts, and keeps no boss's.
/// </summary>
internal static class GildebloonTexts
{
    private static string Key(string name, string english) => ModContent.Localize<ModMain>(name, english);

    public static readonly string GildebloonRepossessionTitle = Key(nameof(GildebloonRepossessionTitle), "Repossession!");
    public static readonly string GildebloonTowerFrozen = Key(nameof(GildebloonTowerFrozen), "1 tower frozen for {0} s");
    public static readonly string GildebloonTowersFrozen = Key(nameof(GildebloonTowersFrozen), "{0} towers frozen for {1} s");
    public static readonly string GildebloonFarmLocked = Key(nameof(GildebloonFarmLocked), "1 Banana Farm locked for {0} s");
    public static readonly string GildebloonFarmsLocked = Key(nameof(GildebloonFarmsLocked), "{0} Banana Farms locked for {1} s");
    public static readonly string GildebloonSeizedFor = Key(nameof(GildebloonSeizedFor), "Repossessed: {0} s");
}
