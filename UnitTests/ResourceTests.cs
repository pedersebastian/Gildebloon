using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Gildebloon.UnitTests;

/// <summary>
/// The compiler can't see a resource or a texture that isn't built in: the code would just find nothing in the game
/// </summary>
public class ResourceTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Gildebloon.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Gildebloon.csproj not found above " + AppContext.BaseDirectory);
    }

    private static string Code() => string.Join("\n", new[] {"Boss", "Visuals"}
        .SelectMany(folder => Directory.GetFiles(Path.Combine(Root, folder), "*.cs"))
        .Select(File.ReadAllText));

    [Fact]
    public void Every_resource_the_code_asks_for_is_in_the_project()
    {
        var project = File.ReadAllText(Path.Combine(Root, "Gildebloon.csproj"));
        var built = Regex.Matches(project, "Include=\"([^\"]+)\" LogicalName=\"([^\"]+)\"")
            .ToDictionary(match => match.Groups[2].Value, match => match.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar));
        var asked = Regex.Matches(Code(), "\"(Gildebloon\\.gildebloon[\\w.-]*)\"").Select(match => match.Groups[1].Value)
            // CBC's EmbeddedText is given the file's name alone
            .Concat(Regex.Matches(Code(), "EmbeddedText\\(\"([^\"]+)\"\\)").Select(match => "Gildebloon." + match.Groups[1].Value)).Distinct().ToArray();

        Assert.Equal(built.Keys.Order(), asked.Order());
        Assert.All(built.Values, file => Assert.True(File.Exists(Path.Combine(Root, file)), file + " is missing"));
    }

    [Theory]
    [InlineData("Gildebloon")]
    [InlineData("GildebloonElite")]
    [InlineData("GildebloonGoldTexture")]
    [InlineData("GildebloonGoldEliteTexture")]
    [InlineData("GildebloonIronTexture")]
    [InlineData("GildebloonIronEliteTexture")]
    [InlineData("GildebloonSackTexture")]
    public void The_pictures_are_there(string name) => Assert.True(File.Exists(Path.Combine(Root, "Images", name + ".png")), name);
}
