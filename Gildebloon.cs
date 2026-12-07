global using BTD_Mod_Helper.Extensions;
using MelonLoader;
using BTD_Mod_Helper;
using Gildebloon;

[assembly: MelonInfo(typeof(Gildebloon.Gildebloon), ModHelperData.Name, ModHelperData.Version, ModHelperData.RepoOwner)]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6")]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6-Epic")]

namespace Gildebloon;

public class Gildebloon : BloonsTD6Mod
{
    public override void OnApplicationStart()
    {
        ModHelper.Msg<Gildebloon>("Gildebloon loaded!");
    }
}