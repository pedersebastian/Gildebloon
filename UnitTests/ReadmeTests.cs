using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Gildebloon.UnitTests;

/// <summary>
/// The numbers in the README are the ones in the code: the tier table, and the shares and seconds in the text. The code is
/// read as text, since it needs the game to compile.
/// </summary>
public class ReadmeTests
{
    private static readonly string Root = FindRoot();
    private static readonly string Code = Read("Boss", "Gildebloon.cs") + Read("Boss", "GildebloonBrain.cs");
    private static readonly string Readme = Regex.Replace(Read("README.md"), @"\s+", " ");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Gildebloon.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Gildebloon.csproj not found above " + AppContext.BaseDirectory);
    }

    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([Root, .. path]));

    private static double Number(string name) =>
        double.Parse(Regex.Match(Code, $@"const \w+ {name} = ([\d._]+)f?;").Groups[1].Value.Replace("_", ""), CultureInfo.InvariantCulture);

    private static string[] List(string name) =>
        Regex.Match(Code, $@" {name} =\s*\[([^\]]*)\]").Groups[1].Value.Split(',').Select(item => item.Trim().Replace("_", "")).ToArray();

    private static string Percent(string name) => (Number(name) * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    [Fact]
    public void The_tier_table_is_the_code()
    {
        var names = new Dictionary<string, string>
        {
            ["CollectorId"] = "MOABs", ["BfbCollectorId"] = "BFBs", ["ZomgCollectorId"] = "ZOMGs", ["FortifiedZomgCollectorId"] = "fortified ZOMGs"
        };
        string Health(string name, int tier) => int.Parse(List(name)[tier]).ToString("N0", CultureInfo.InvariantCulture);
        for (var tier = 0; tier < 5; tier++)
        {
            var count = List("Collectors")[tier];
            Assert.Contains($"| {tier + 1} | {Health("Health", tier)} | {Health("EliteHealth", tier)} | {count} {names[List("CollectorsFor")[tier]]} | " +
                            $"{count} {names[List("EliteCollectorsFor")[tier]]} | {List("SeizeRadii")[tier]} |", Readme);
        }
    }

    [Fact]
    public void The_text_has_the_numbers_of_the_code()
    {
        foreach (var text in new[]
                 {
                     $"every {Number("TollSeconds")} seconds it takes {Percent("TollShare")} of your cash (Elite: {Percent("EliteTollShare")})",
                     $"if it loses {Percent("SkittishShare")} of its full health within one second",
                     $"once every {Number("DashCooldownSeconds")} seconds",
                     $"nothing has hit it for {Number("InterestQuietSeconds")} seconds, the cash in its Vault grows by {Percent("InterestShare")}",
                     $"It can't be damaged for {Number("SkullSeconds")} seconds",
                     $"It takes {Percent("SkullShare")} of your cash (Elite: {Percent("EliteSkullShare")})",
                     $"at most {Percent("SkullShield")} of its full health (Elite: {Percent("EliteSkullShield")})",
                     $"lasts {Number("ShieldSeconds")} seconds (Elite: {Number("EliteShieldSeconds")})",
                     $"Towers near it stop attacking for {Number("FreezeSeconds")} seconds",
                     $"locked for {Number("SeizeSeconds")} seconds"
                 })
            Assert.Contains(text, Readme);
        Assert.Equal((1.5, 0.5, 1.2, 0.5), (Number("AcidDamage"), Number("CashTowerDamage"), Number("PayoutFactor"), Number("ShieldedSpeed")));
    }

    [Fact]
    public void What_a_Tax_Collector_takes_is_the_code()
    {
        var shares = Regex.Matches(Code, @"\(\w*CollectorId, ""(\w+)"", ([\d.]+),").ToDictionary(match => match.Groups[1].Value,
            match => (double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 100).ToString("0", CultureInfo.InvariantCulture) + "%");
        Assert.Contains($"MOAB {shares["Moab"]}, BFB {shares["Bfb"]}, ZOMG {shares["Zomg"]}, fortified ZOMG {shares["ZomgFortified"]}", Readme);
    }

    /// <summary>Every picture and page of this repository that the README and the docs point to is there</summary>
    [Fact]
    public void Links_to_files_lead_somewhere()
    {
        foreach (var file in Directory.GetFiles(Root, "*.md").Concat(Directory.GetFiles(Path.Combine(Root, "docs"), "*.md")))
        {
            var text = File.ReadAllText(file);
            var links = Regex.Matches(text, @"\]\((?!https?:|#)([^)#\s]+)").Concat(Regex.Matches(text, @"src=""(?!https?:)([^""]+)""")).Select(match => match.Groups[1].Value);
            Assert.All(links, link => Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(file)!, link)), $"{Path.GetFileName(file)}: {link}"));
        }
    }
}
