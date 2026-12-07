using BTD_Mod_Helper;
using GildebloonMod;
using MelonLoader;

[assembly: MelonInfo(typeof(ModMain), GildebloonMod.ModHelperData.Name, GildebloonMod.ModHelperData.Version, GildebloonMod.ModHelperData.RepoOwner)]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6")]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6-Epic")]
[assembly: MelonAdditionalDependencies("CustomBossChallenge")]

namespace GildebloonMod;

/// <summary>
/// The mod. The boss itself is <see cref="GildebloonBoss"/>, which Custom Boss Challenge finds and runs.
/// </summary>
public class ModMain : BloonsTD6Mod;
