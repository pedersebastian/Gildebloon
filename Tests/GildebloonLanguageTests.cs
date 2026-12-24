using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using CustomBossChallenge.Api;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using Il2CppAssets.Scripts.Unity.UI_New.InGame.TowerSelectionMenu;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppNinjaKiwi.Localization;
using Il2CppTMPro;
using Newtonsoft.Json;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;

namespace GildebloonMod;

/// <summary>
/// In other languages Gildebloon's texts show every letter, in the right order and in their place: the Repossession
/// banner with one and with many of everything, the line for a seized tower, and its name on the Game Over screen. Its
/// amounts are written like the player's own cash: $12,345, $12.345 or $12 345. The
/// fonts differ between languages and only have the letters the game itself needs: one they lack shows as a box.
/// <para>
/// <c>CBC_LANGUAGES=German,Thai</c> picks the languages, <c>CBC_LANGUAGES=All</c> takes every one the game has
/// (<c>Monkey</c> is its joke language, which shows the mod's English). Without it, one for each font and the longest
/// words. <c>CBC_SCREENSHOTS=folder</c> also saves what was checked, in a game with a window.
/// </para>
/// </summary>
[FullSuiteOnly("a match in each of several languages")]
public class GildebloonLanguageTest : GildebloonTest
{
    private static readonly string[] Hard = ["Arabic", "ChineseSimplified", "ChineseTraditional", "Japanese", "Korean", "Polish", "Russian", "Spanish", "Thai"];

    /// <summary>The banner starts this much bigger than it stays (GildebloonHud.Update)</summary>
    private const float BannerPop = 1.15f;

    private readonly List<string> problems = new();
    private string language = "";

    protected override IEnumerator RunOn()
    {
        var original = LocalizationManager.Instance.ActiveLanguage;
        Log($"the player's language is {original}, the screen {Screen.width}x{Screen.height}");
        foreach (var name in Picked())
        {
            language = name;
            yield return ToMainMenu();
            yield return SwitchTo(TestLanguage.Parse(name)!.Value);
            var before = problems.Count;
            yield return CheckLanguage();
            Log($"{name}: checked, {problems.Count - before} problem(s)");
        }

        yield return ToMainMenu();
        yield return SwitchTo(original);
        AssertEquals(string.Join("\n", problems), "", "Texts that don't show as they should");
    }

    private static string[] Picked()
    {
        var picked = System.Environment.GetEnvironmentVariable("CBC_LANGUAGES")?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (picked is not {Length: > 0}) return Hard;
        return picked.Contains("All") ? LocalizationTest.Languages.Append("Monkey").ToArray() : picked;
    }

    private IEnumerator SwitchTo(Language wanted)
    {
        var task = LocalizationManager.Instance.UpdateLanguageAsync(wanted);
        yield return WaitFor(() => task.IsCompleted, $"Switching to {wanted}", 30);
        yield return new WaitForSecondsRealtime(0.5f);
        AssertEquals(LocalizationManager.Instance.ActiveLanguage, wanted, "Language");
    }

    private IEnumerator CheckLanguage()
    {
        CheckTranslation();

        yield return SpawnGildebloon(1_000_000);
        var bridge = InGame.instance.bridge;
        var towers = bridge.Simulation.towerManager;
        var match = InGame.instance.GetGameModel();
        var boss = CurrentBoss;
        CreateTowerAt(bridge, new Vector2(boss.Position.X + 25, boss.Position.Y + 30), match.GetTowerFromId("BananaFarm"), costOverride: 0);
        CreateTowerAt(bridge, new Vector2(boss.Position.X + 45, boss.Position.Y - 25), match.GetTowerFromId("DartMonkey"), costOverride: 0);
        yield return WaitFor(() => towers.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList().Count > 0 &&
                                   towers.GetTowersByBaseId("DartMonkey").ToList().Count > 0, "The farm and the monkey", 10);
        var farm = towers.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList()[0];
        yield return WaitFor(() => GildebloonHud.Panel != null, "The Vault", 10);

        // The banner of a real Repossession
        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => GildebloonHud.Banner != null, "The Repossession banner", 5);
        yield return new WaitForSecondsRealtime(0.5f);
        var banner = AssertNotNull(GildebloonHud.Banner, "The banner is up")!;
        var title = GildebloonTexts.GildebloonRepossessionTitle.Shown();
        Log($"{language}: banner {string.Join(" / ", Lines(banner))}, in {banner.font.name}, outline {banner.fontSharedMaterial.GetFloat("_OutlineWidth"):0.00}");
        var real = Lines(banner);
        Expect(real.Count == 4 && Same(real[0], title), $"the real banner shows {string.Join(" / ", real)}");
        CheckFont(banner);
        yield return Screenshot($"gildebloon-language-{language}-banner");
        yield return CheckMoney(banner, real.Count > 1 ? real[1] : "");

        // And the longest it can get, in the same frame: one of everything and many of everything
        foreach (var many in new[] {1, 99})
        {
            var what = new GildebloonBrain.Repossession(999_999_999, many, many, 50, boss);
            GildebloonHud.FillBanner(what);
            banner.transform.localScale = Vector3.one * BannerPop;
            CheckText(banner, $"banner with {many}", GildebloonHud.BannerLines(what).Prepend(title).ToList());
            var ink = InkRect(banner);
            Log($"{language}: banner with {many} is {ink.width / Screen.height:0.00} x {ink.height / Screen.height:0.00} of the screen's height");
            Expect(ink.width <= Screen.height * 4f / 3, $"the banner with {many} is wider than a 4:3 screen: {ink.width / Screen.height:0.00} of its height");
            var vault = ScreenRect(GildebloonHud.Panel!.GetComponent<RectTransform>());
            Expect(!ink.Overlaps(vault), $"the banner with {many} {ink} runs into the Vault {vault}");
        }
        yield return Screenshot($"gildebloon-language-{language}-banner-long");

        // The seized farm selected
        TowerSelectionMenu.instance.SelectTower(bridge.GetAllTowers().ToList().First(tower => tower.tower.Pointer == farm.Pointer));
        yield return WaitForEachFrame(() => GildebloonHud.SeizedLine != null, "The seized farm's line", 5);
        yield return new WaitForSecondsRealtime(0.7f);
        var line = AssertNotNull(GildebloonHud.SeizedLine, "The seized farm's line is up")!;
        Log($"{language}: seized line {string.Join(" / ", Lines(line))}, in {line.font.name}");
        CheckFont(line);
        yield return Screenshot($"gildebloon-language-{language}-seized");
        line.text = GildebloonTexts.GildebloonSeizedFor.Shown(GildebloonBrain.SeizeSeconds);
        CheckText(line, "seized line", [GildebloonTexts.GildebloonSeizedFor.Shown(GildebloonBrain.SeizeSeconds)]);
        TowerSelectionMenu.instance.DeselectTower();

        // Its name on the Game Over screen
        boss.Leaked();
        Il2CppAssets.Scripts.Unity.UI_New.GameOver.BossDefeatScreen? screen = null;
        yield return LoseAndOpenDefeatScreen(found => screen = found);
        // The name comes after the screen's "Game Over"
        List<TMP_Text> Named() => screen!.GetComponentsInChildren<TMP_Text>(false)
            .Where(text => text.isActiveAndEnabled && text.Shown().Contains(Gildebloon.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        for (var start = Time.realtimeSinceStartup; Named().Count == 0 && Time.realtimeSinceStartup - start < 8;) yield return null;
        yield return new WaitForSecondsRealtime(1);
        var named = Named();
        Expect(named.Count > 0, "the Game Over screen doesn't name Gildebloon: " + string.Join(" | ",
            screen!.GetComponentsInChildren<TMP_Text>(true).Select(text => $"{text.name} '{text.Shown()}' {text.isActiveAndEnabled}")));
        foreach (var text in named)
        {
            text.ForceMeshUpdate();
            var lines = Lines(text);
            Log($"{language}: Game Over screen {string.Join(" / ", lines)}, in {text.font.name}");
            Expect(string.Concat(lines).Contains(Gildebloon.Name, StringComparison.OrdinalIgnoreCase) && !text.isTextTruncated && !text.isTextOverflowing,
                $"the Game Over screen's {text.name} shows {string.Join(" / ", lines)}");
        }
        yield return Screenshot($"gildebloon-language-{language}-defeat");
    }

    /// <summary>
    /// The Vault and the banner write amounts as the game writes the player's cash, spaces and all, in a font that has
    /// every character of it, and a big one fits in the Vault
    /// </summary>
    private IEnumerator CheckMoney(TMP_Text banner, string inBanner)
    {
        // The game's text can be a moment behind the cash itself
        string Cash() => string.Concat(Lines(AssertNotNull(GildebloonHud.CashText(), "The player's cash on the screen")!));
        string Wanted() => GildebloonHud.Money(Math.Floor(InGame.instance.bridge.GetCash(-1)));
        for (var start = Time.realtimeSinceStartup; Cash() != Wanted() && Time.realtimeSinceStartup - start < 3;) yield return null;
        var amount = GildebloonHud.Panel!.transform.Find("Amount").GetComponent<TMP_Text>();
        var between = GildebloonHud.Money(100_000)[^4];
        Log($"{language}: the game's cash {Cash()}, the Vault {GildebloonHud.Shown}, between thousands U+{(int) between:X4}");
        Expect(Cash() == Wanted(), $"the game shows the cash as {Cash()} and Gildebloon as {Wanted()}");
        Expect(Cash().Length > 5 && Cash()[^4] == between, $"the game's {Cash()} has no U+{(int) between:X4} between thousands");
        Expect(GildebloonHud.Shown == GildebloonHud.Money(GildebloonBrain.Stolen), $"the Vault shows {GildebloonHud.Shown}");
        Expect(inBanner.StartsWith("-$", StringComparison.Ordinal) && inBanner.Length > 5 && inBanner[^4] == between,
            $"the banner shows the amount as {inBanner}");

        foreach (var text in new[] {amount, banner})
        {
            var missing = GildebloonHud.Money(1_234_567_890).Distinct().Where(letter => !text.font.HasCharacter(letter, true, false)).ToList();
            Expect(missing.Count == 0, $"{text.name}'s font {text.font.name} lacks {string.Join(" ", missing.Select(letter => $"U+{(int) letter:X4}"))}");
        }

        var change = GildebloonHud.Panel.transform.Find("Change").GetComponent<TMP_Text>();
        foreach (var (text, sign) in new[] {(amount, ""), (change, "+")})
        {
            var shown = text.text;
            text.text = sign + GildebloonHud.Money(999_999_999);
            CheckText(text, $"Vault's {text.name}", [sign + GildebloonHud.Money(999_999_999)]);
            text.text = shown;
        }
    }

    /// <summary>The game has the mod's translation for this language, not the English one</summary>
    private void CheckTranslation()
    {
        var file = language == "Monkey" ? "English" : language;
        var assembly = typeof(ModMain).Assembly;
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(name => name.EndsWith($".{file}.json", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(AssertNotNull(resource, $"No {file} translation in the mod")!)!);
        foreach (var (key, text) in JsonConvert.DeserializeObject<Dictionary<string, string>>(reader.ReadToEnd())!)
            Expect(CbcText.Shape(text) == CbcText.Shape(key.Localize()), $"{key} is {key.Localize()} instead of {text}");
    }

    /// <summary>Every letter of the mod's texts is in the font <paramref name="text"/> has, whichever of them shows now</summary>
    private void CheckFont(TMP_Text text)
    {
        var missing = GildebloonTexts.All.SelectMany(key => key.Shown(0, 0)).Concat("$-+,0123456789" + Gildebloon.Name).Distinct()
            .Where(letter => !char.IsWhiteSpace(letter) && !text.font.HasCharacter(letter, true, false)).ToList();
        Expect(missing.Count == 0, $"{text.name}'s font {text.font.name} lacks {string.Join(" ", missing.Select(letter => $"{letter} U+{(int) letter:X4}"))}");
    }

    /// <summary>It shows exactly these lines, whole, inside its box and on the screen</summary>
    private void CheckText(TMP_Text text, string what, IReadOnlyList<string> expected)
    {
        text.ForceMeshUpdate();
        var lines = Lines(text);
        Expect(lines.Count == expected.Count && lines.Zip(expected).All(pair => Same(pair.First, pair.Second)),
            $"the {what} shows {string.Join(" / ", lines)} instead of {string.Join(" / ", expected)}");
        Expect(!text.isTextTruncated && !text.isTextOverflowing, $"the {what} is cut off or runs out of its box");
        var ink = InkRect(text);
        Expect(ink.width > 1, $"the {what} shows nothing");
        Expect(Colliding(text) == null, $"the {what} has letters running into the line under them: {Colliding(text)}");
        Expect(Inside(ink, ScreenRect(text.rectTransform)), $"the {what} {ink} is outside its box {ScreenRect(text.rectTransform)}");
        Expect(Inside(ink, new Rect(0, 0, Screen.width, Screen.height)), $"the {what} {ink} is outside the screen");
    }

    /// <summary>
    /// What a text shows, line by line from the top and each from left to right: the letters it was laid out with, with
    /// a box for each one its font lacks. The text it was given can't tell: a right-to-left one is kept reversed.
    /// </summary>
    private static List<string> Lines(TMP_Text text)
    {
        var info = text.textInfo;
        var lines = new SortedDictionary<int, string>();
        for (var i = 0; i < info.characterCount; i++)
        {
            var character = info.characterInfo[i];
            var letter = character.character;
            if (char.IsControl(letter) || letter == '\u200B') continue;
            var line = lines.GetValueOrDefault(character.lineNumber, "");
            lines[character.lineNumber] = text.isRightToLeftText ? letter + line : line + letter;
        }
        return lines.Values.ToList();
    }

    /// <summary>The same but for spaces, which the game adds between Japanese and Latin words</summary>
    private static bool Same(string shown, string expected) => ScreenText.WithoutSpaces(shown) == ScreenText.WithoutSpaces(expected);

    private void Expect(bool condition, string problem)
    {
        if (condition) return;
        problems.Add($"{language}: {problem}");
        Log($"PROBLEM {language}: {problem}");
    }

    // CBC has these for its own tests only

    private static bool Inside(Rect inner, Rect outer) =>
        inner.xMin >= outer.xMin - 2 && inner.xMax <= outer.xMax + 2 && inner.yMin >= outer.yMin - 2 && inner.yMax <= outer.yMax + 2;

    private static Rect ScreenRect(RectTransform rect)
    {
        var corners = new Il2CppStructArray<Vector3>(4);
        rect.GetWorldCorners(corners);
        return OnScreen(rect, corners[0], corners[2]);
    }

    /// <summary>
    /// Two letters on lines under each other that are drawn over one another, like the tail of a g and the ring of an Å
    /// under it, or null when the lines keep apart
    /// </summary>
    private static string? Colliding(TMP_Text text)
    {
        var info = text.textInfo;
        var padding = text.GetPaddingForMaterial();
        var letters = Enumerable.Range(0, info.characterCount).Select(i => info.characterInfo[i]).Where(letter => letter.isVisible)
            .Select(letter => (letter.character, letter.lineNumber, Box: Rect.MinMaxRect(
                letter.bottomLeft.x + padding * letter.scale, letter.bottomLeft.y + padding * letter.scale,
                letter.topRight.x - padding * letter.scale, letter.topRight.y - padding * letter.scale))).ToList();
        foreach (var above in letters)
        {
            foreach (var below in letters)
            {
                if (below.lineNumber == above.lineNumber + 1 && above.Box.Overlaps(below.Box)) return $"{above.character} and {below.character}";
            }
        }
        return null;
    }

    /// <summary>Where the letters are drawn, without the room round each for its outline and shadow</summary>
    private static Rect InkRect(TMP_Text text)
    {
        var info = text.textInfo;
        var padding = text.GetPaddingForMaterial();
        var (min, max) = (new Vector3(float.MaxValue, float.MaxValue), new Vector3(float.MinValue, float.MinValue));
        for (var i = 0; i < info.characterCount; i++)
        {
            var character = info.characterInfo[i];
            if (!character.isVisible) continue;
            var room = padding * character.scale;
            min = Vector3.Min(min, character.bottomLeft + new Vector3(room, room));
            max = Vector3.Max(max, character.topRight - new Vector3(room, room));
        }
        return min.x > max.x ? Rect.zero : OnScreen(text.rectTransform, text.transform.TransformPoint(min), text.transform.TransformPoint(max));
    }

    private static Rect OnScreen(RectTransform on, Vector3 min, Vector3 max)
    {
        var canvas = on.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var (a, b) = (RectTransformUtility.WorldToScreenPoint(camera, min), RectTransformUtility.WorldToScreenPoint(camera, max));
        return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
    }
}
