using System;
using System.Collections;
using GildebloonMod;

namespace GildebloonMod;

/// <summary>
/// Writes the website's file for Gildebloon (CBC's docs/boss-api.md) when CBC_WEB_DATA names CBC's web/src/data
/// </summary>
public class GildebloonWebDataTest : BossModTest
{
    protected override IEnumerator Run()
    {
        var folder = System.Environment.GetEnvironmentVariable("CBC_WEB_DATA");
        var boss = BTD_Mod_Helper.Api.ModContent.GetInstance<GildebloonBoss>();
        var json = BossWebData.Of(boss);
        AssertEquals(boss.BossName, (string?) json["name"], "The file's boss");
        if (string.IsNullOrEmpty(folder)) yield break;
        Log($"wrote {BossWebData.WriteTo(folder, boss)}");
    }
}
