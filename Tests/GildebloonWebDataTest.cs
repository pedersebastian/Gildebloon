using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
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
        if (!string.IsNullOrEmpty(folder))
        {
            Log($"wrote {BossWebData.WriteTo(folder, boss)}");
            yield break;
        }

        // The website's copy is committed in CBC's repository, next to this one
        var root = typeof(GildebloonWebDataTest).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "CBC.RepoRoot")?.Value;
        var committed = root == null ? null
            : Path.Combine(root, "..", "CustomBossChallenge", "web", "src", "data", BossWebData.FileName(boss.BossName));
        if (committed == null || !File.Exists(committed))
        {
            Skip("CBC's repository isn't next to this one, or this is a Release build");
            yield break;
        }

        // Through text like the file, so floats compare equal to the numbers read back
        Assert(JToken.DeepEquals(JToken.Parse(File.ReadAllText(committed)), JToken.Parse(json.ToString(Formatting.None))),
            "CBC's web/src/data/modbosses/gildebloon.json is out of date: run this test with CBC_WEB_DATA=<CBC>/web/src/data");
    }
}
