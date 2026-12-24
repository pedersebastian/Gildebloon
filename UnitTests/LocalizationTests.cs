using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Gildebloon.UnitTests;

/// <summary>
/// The texts in every language: a missing one shows in English, and a wrong {0} makes the game fail as it shows the text
/// </summary>
public class LocalizationTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Gildebloon.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Gildebloon.csproj not found above " + AppContext.BaseDirectory);
    }

    private static Dictionary<string, string> Texts(string language) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Root, "Localization", language + ".json")))!;

    private static string[] Placeholders(string text) => Regex.Matches(text, @"\{\d+\}").Select(match => match.Value).Order().ToArray();

    public static TheoryData<string> Languages() =>
        new(Directory.GetFiles(Path.Combine(Root, "Localization"), "*.json").Select(file => Path.GetFileNameWithoutExtension(file)!));

    /// <summary>The English file is what the code says, in both the texts and their number</summary>
    [Fact]
    public void English_is_the_code()
    {
        var code = Regex.Matches(File.ReadAllText(Path.Combine(Root, "Boss", "GildebloonTexts.cs")), @"Key\(nameof\((\w+)\), ""([^""]*)""\)")
            .ToDictionary(match => "Gildebloon-" + match.Groups[1].Value, match => match.Groups[2].Value);
        Assert.NotEmpty(code);
        Assert.Equal(code.OrderBy(text => text.Key), Texts("English").OrderBy(text => text.Key));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_language_has_every_text_with_its_numbers(string language)
    {
        var english = Texts("English");
        var texts = Texts(language);
        Assert.Equal(english.Keys.Order(), texts.Keys.Order());
        Assert.All(texts, text =>
        {
            Assert.False(string.IsNullOrWhiteSpace(text.Value), text.Key);
            Assert.Equal(Placeholders(english[text.Key]), Placeholders(text.Value));
        });
    }
}
