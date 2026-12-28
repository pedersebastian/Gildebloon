using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using Il2CppAssets.Scripts.Unity.UI_New.InGame.TowerSelectionMenu;
using Il2CppTMPro;
using UnityEngine;
using static CustomBossChallenge.Tests.TestUtils;
using static GildebloonMod.OnScreen;

namespace GildebloonMod;

/// <summary>
/// What Gildebloon shows on the screen, on every common screen format: the Vault with what went in last, the shield bar,
/// the banner, what it took at the cash and the line of a seized tower are on the screen, whole, and clear of the game's
/// buttons and texts and of each other. The game's canvas scales with the screen, so the format is what matters and small
/// sizes are enough. The size also changes in the middle of a match, where the Vault must follow the health bar.
/// All problems are collected, so one run tells them all.
/// <para>
/// <c>CBC_RESOLUTIONS=1024x768</c> looks at those sizes only, and <c>CBC_SCREENSHOTS=folder</c> also saves what was
/// checked, in a game with a window.
/// </para>
/// </summary>
[FullSuiteOnly("looks at the screen in five formats")]
public class GildebloonScreenTest : GildebloonTest
{
    private static readonly (string Name, int Width, int Height)[] Formats =
        [("16:9", 1280, 720), ("16:10", 1280, 800), ("4:3", 1024, 768), ("21:9", 1680, 720), ("32:9", 1920, 540)];

    private static readonly string[] Abilities = ["DartMonkey-040", "BoomerangMonkey-040", "TackShooter-040", "IceMonkey-040", "GlueGunner-040"];

    private readonly List<string> problems = new();
    private string at = "";

    protected override IEnumerator RunOn()
    {
        var (width, height, mode) = (Screen.width, Screen.height, Screen.fullScreenMode);
        try
        {
            foreach (var (name, w, h) in Sizes())
            {
                at = name;
                yield return Resize(w, h, FullScreenMode.Windowed);
                yield return CheckFormat(name.Replace(':', 'x'));
                yield return ToMainMenu();
            }

            yield return CheckResized();
            yield return ToMainMenu();
        }
        finally
        {
            Screen.SetResolution(width, height, mode);
        }
        yield return Resize(width, height, mode);
        AssertEquals(string.Join("\n", problems.Distinct()), "", "Problems on some screen formats");
    }

    private static (string Name, int Width, int Height)[] Sizes()
    {
        var chosen = (System.Environment.GetEnvironmentVariable("CBC_RESOLUTIONS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return chosen.Length == 0 ? Formats : chosen.Select(size => size.Split('x')).Select(size => ($"{size[0]}x{size[1]}", int.Parse(size[0]), int.Parse(size[1]))).ToArray();
    }

    private IEnumerator Resize(int width, int height, FullScreenMode mode)
    {
        Screen.SetResolution(width, height, mode);
        yield return WaitFor(() => Screen.width == width && Screen.height == height, $"A screen of {width}x{height}", 5);
        // The game's own layout follows the screen a moment later
        yield return new WaitForSecondsRealtime(0.75f);
    }

    private IEnumerator CheckFormat(string file)
    {
        yield return SpawnGildebloon(1_000_000);
        var bridge = InGame.instance.bridge;
        var towers = bridge.Simulation.towerManager;
        var match = InGame.instance.GetGameModel();
        var boss = CurrentBoss;
        CreateTowerAt(bridge, new Vector2(boss.Position.X + 25, boss.Position.Y + 30), match.GetTowerFromId("BananaFarm"), costOverride: 0);
        yield return WaitFor(() => towers.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList().Count > 0, "The farm", 10);
        var farm = towers.GetTowersByBaseId(GildebloonBrain.FarmBaseId).ToList()[0];
        yield return WaitFor(() => Vault != null, "The Vault", 10);
        // the boss panel has slid in
        yield return new WaitForSecondsRealtime(1.5f);

        boss.SetHealth((int) (boss.bloonModel.maxHealth * 0.79f));
        yield return WaitForEachFrame(() => GildebloonHud.Banner != null, "The Repossession banner", 5);
        // Towers with abilities, whose buttons take room too; now that it can't be hurt for a moment
        foreach (var (ability, i) in Abilities.Select((ability, i) => (ability, i)))
            CreateTowerAt(bridge, new Vector2(100, -90 + i * 40), match.GetTowerFromId(ability), costOverride: 0);
        yield return new WaitForSecondsRealtime(0.6f);
        var panel = Vault!.GetComponent<RectTransform>();
        var banner = AssertNotNull(GildebloonHud.Banner, "The banner is up")!;
        Expect(VaultText.text.Contains("  +$"), "what went into the Vault doesn't show");
        Expect(Inside(InkRect(VaultText), ScreenRect(panel)), "the Vault's text is outside it");
        Check(new()
        {
            ["the Vault"] = ScreenRect(panel), ["the banner"] = InkRect(banner),
            ["the shield bar"] = ScreenRect(AssertNotNull(ShieldBarOnScreen, "The shield bar")!.GetComponent<RectTransform>())
        });
        foreach (var pop in GildebloonHud.CashPops) Check(new() {[$"'{pop.text}' at the cash"] = InkRect(pop)});
        yield return Screenshot($"gildebloon-screen-{file}-skull");

        // The seized farm selected
        TowerSelectionMenu.instance.SelectTower(bridge.GetAllTowers().ToList().First(tower => tower.tower.Pointer == farm.Pointer));
        yield return WaitForEachFrame(() => SeizedLine != null, "The seized farm's line", 5);
        yield return new WaitForSecondsRealtime(3f);
        Check(new() {["the seized line"] = InkRect(SeizedLine!), ["the Vault"] = ScreenRect(panel)});
        yield return Screenshot($"gildebloon-screen-{file}-selected");
        TowerSelectionMenu.instance.DeselectTower();
    }

    /// <summary>A match in which the window changes its size: from wide to narrow and back</summary>
    private IEnumerator CheckResized()
    {
        yield return SpawnGildebloon(1_000_000);
        yield return WaitFor(() => Vault != null, "The Vault", 10);
        yield return new WaitForSecondsRealtime(1.5f);
        foreach (var (w, h) in new[] {(1280, 720), (1024, 768), (1680, 720), (1280, 720)})
        {
            at = $"resized to {w}x{h} in a match";
            yield return Resize(w, h, FullScreenMode.Windowed);
            Check(new() {["the Vault"] = ScreenRect(Vault!.GetComponent<RectTransform>())});
        }
    }

    /// <summary>Each part is on the screen, and covers no other part, none of the game's buttons and none of its texts</summary>
    private void Check(Dictionary<string, Rect> parts)
    {
        var screen = new Rect(0, 0, Screen.width, Screen.height);
        var others = GameControls().Concat(GameTexts()).Where(other => screen.Overlaps(other.Rect)).ToList();
        foreach (var (name, rect) in parts)
        {
            Log($"{at}: {name} {Describe(rect)}");
            Expect(rect.width > 1 && Inside(rect, screen), $"{name} ({Describe(rect)}) is not on the screen");
            foreach (var (otherName, other) in parts.Where(part => string.CompareOrdinal(part.Key, name) > 0))
                Expect(!Overlap(rect, other), $"{name} ({Describe(rect)}) covers {otherName} ({Describe(other)})");
            foreach (var (otherName, other) in others)
                Expect(!Overlap(rect, other), $"{name} ({Describe(rect)}) covers the game's {otherName} ({Describe(other)})");
        }
    }

    private void Expect(bool condition, string problem)
    {
        if (condition) return;
        problems.Add($"{at}: {problem}");
        Log($"PROBLEM {at}: {problem}");
    }

    private static bool Overlap(Rect a, Rect b) =>
        a.xMin < b.xMax - 2 && b.xMin < a.xMax - 2 && a.yMin < b.yMax - 2 && b.yMin < a.yMax - 2;

    private static string Describe(Rect rect) => $"x {rect.xMin:0}-{rect.xMax:0}, y {rect.yMin:0}-{rect.yMax:0}";

    private static bool Ours(Transform transform) =>
        transform.GetComponentsInParent<Transform>(true).Any(parent => parent.name.StartsWith(Gildebloon.Name) || parent.name is "Repossession" or "CustomBossPanel" or "CustomBossTowerLine" or "CustomBossShield");

    /// <summary>The buttons on the screen, but for ones as big as a quarter of it, which only catch clicks</summary>
    private static IEnumerable<(string Name, Rect Rect)> GameControls() =>
        UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Selectable>().Where(control => control.isActiveAndEnabled && !Ours(control.transform) && OnAScreenCanvas(control) && !FarAbility(control.name))
            .Select(control => ($"button {control.name}", ScreenRect(control.GetComponent<RectTransform>())))
            .Where(control => control.Item2.width * control.Item2.height < Screen.width * Screen.height / 4f);

    private static IEnumerable<(string Name, Rect Rect)> GameTexts() =>
        UnityEngine.Object.FindObjectsOfType<TMP_Text>().Where(text => text.isActiveAndEnabled && text.color.a > 0.05f &&
                !string.IsNullOrWhiteSpace(text.text) && !Ours(text.transform) && OnAScreenCanvas(text))
            .Select(text => ($"text '{text.text}'", InkRect(text))).Where(text => text.Item2.width > 1);

    /// <summary>The tower menu's place for a selected tower's third ability and on: hardly any tower has as many</summary>
    private static bool FarAbility(string name) => name.StartsWith("Ability ") && name[^1] >= '3';

    private static bool OnAScreenCanvas(Component component) =>
        component.GetComponentInParent<Canvas>()?.rootCanvas is { } canvas && canvas.renderMode != RenderMode.WorldSpace;
}
