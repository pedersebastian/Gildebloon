using BTD_Mod_Helper;
using GildebloonMod;
using MelonLoader;

[assembly: MelonInfo(typeof(ModMain), GildebloonMod.ModHelperData.Name, GildebloonMod.ModHelperData.Version, GildebloonMod.ModHelperData.RepoOwner)]
// The assembly's version is the mod's, so CBC's in-game test receipt names the version that was tested (the csproj
// turns off the SDK's own AssemblyVersion, which would be 1.0.0)
[assembly: System.Reflection.AssemblyVersion(GildebloonMod.ModHelperData.Version)]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6")]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6-Epic")]
[assembly: MelonAdditionalDependencies("CustomBossChallenge")]

namespace GildebloonMod;

/// <summary>
/// The mod. The boss itself is <see cref="GildebloonBoss"/>, which Custom Boss Challenge finds and runs.
/// </summary>
public class ModMain : BloonsTD6Mod
{
    /// <summary>Before CBC's own update, which every mod gets at 0</summary>
    private const int BeforeCbc = -100;

    public override void OnApplicationStart() => MelonEvents.OnUpdate.Subscribe(GildebloonLook.PutOnBoss, BeforeCbc);
}
