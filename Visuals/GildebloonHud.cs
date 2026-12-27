using System;
using System.Collections.Generic;
using System.Linq;
using BTD_Mod_Helper.Api.Components;
using BTD_Mod_Helper.Api.Enums;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using Il2CppAssets.Scripts.Unity.UI_New.InGame.Races;
using Il2CppAssets.Scripts.Unity.UI_New.InGame.Stats;
using Il2CppTMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GildebloonMod;

/// <summary>
/// Gildebloon on the screen (#25):
/// <list type="bullet">
/// <item>its Vault under the left end of the boss's health bar: a gold coin with what it has stolen, what went in last, and a bar that
/// fills up until the next Toll, red just before it, so there is time to spend the cash first. The amount lights up as
/// Elite's Interest comes;</item>
/// <item>what it takes and pays back, at the player's own cash: "-$700" (or "+$840") under the cash at the top left,
/// and coins flying from the cash to Gildebloon (or back), so it is plain where the money went;</item>
/// <item>the Repossession at a skull: a big "Repossession!" with what it took under it, on the half of the screen
/// Gildebloon isn't on, so it doesn't cover it;</item>
/// <item>the shield from a skull: a gold bar under the skulls, like the game's bar for Diamondback's tail (#27);</item>
/// <item>a selected seized tower's time left.</item>
/// </list>
/// Made with Mod Helper's components once, as a template that lasts the session, and copied into each match as plain
/// Unity objects that go with it: Mod Helper's panels and texts are never quite freed, and making a dozen each match
/// kept about 1.2 MB of the game's memory a match (2026-11-22, GildebloonCostTest).
/// </summary>
public static class GildebloonHud
{
    public const string Name = "GildebloonVault";

    private const float ChangeSeconds = 2.5f;

    /// <summary>How long coins take between the cash and Gildebloon, and how long "-$700" shows at the cash</summary>
    private const float FlySeconds = 0.8f;

    private const float CashPopSeconds = 1.8f;

    /// <summary>How many "-$700" show under each other at the cash at most</summary>
    private const int MostPops = 4;

    private static GameObject? panel;
    private static TMP_Text? amount;
    private static TMP_Text? change;

    /// <summary>What <see cref="amount"/> shows, so it is written only when it changes: NaN before the first</summary>
    private static double amountShown = double.NaN;

    /// <summary>The bar that fills until the next Toll, and the seconds before it in which it is red</summary>
    private static UnityEngine.UI.Image? tollFill;
    private const float TollSoonSeconds = 1.5f;
    private static readonly Color TollSoon = new(1f, 0.35f, 0.25f);

    /// <summary>How full the bar of the next Toll is, for tests</summary>
    public static float TollShown => tollFill != null && tollFill.isActiveAndEnabled ? tollFill.fillAmount : 0;

    /// <summary>How long the amount is lit up after Interest came, and since when</summary>
    private const float InterestSeconds = 0.45f;
    private static float interestStart = -100;
    private static readonly Color AmountColor = new(1f, 0.85f, 0.3f), InterestColor = new(0.6f, 1f, 0.45f);

    /// <summary>How many times Interest lit the amount up, for tests</summary>
    public static int InterestShown { get; private set; }

    /// <summary>What <see cref="change"/> shows; amounts that come at about the same time are shown as one</summary>
    private static double changeShown;
    private const float SameSeconds = 0.3f;

    /// <summary>
    /// The shield from a skull: a gold bar under the skulls that empties as it is hit (#27). A copy of the bar the game
    /// shows there for Diamondback's tail, so it looks like the game's own and goes with the boss panel.
    /// </summary>
    private static GameObject? shieldBar;

    /// <summary>The bar's mask, filled from the left as far as the shield is left, and the gold inside it</summary>
    private static UnityEngine.UI.Image? shieldFill;
    private static UnityEngine.UI.Image? shieldGold;

    /// <summary>Where the copy sits, and the game's own bars that can show there too, so it goes under them</summary>
    private static Vector2 shieldAt;
    private static GameObject?[] gameBars = [];

    private static readonly Color Gold = new(1f, 0.78f, 0.1f);
    private static readonly Color GoldBlink = new(1f, 0.97f, 0.75f);

    /// <summary>How full the shield bar shows, 0 when hidden, for tests</summary>
    public static float ShieldShown => shieldBar != null && shieldBar.activeInHierarchy && shieldFill != null ? shieldFill.fillAmount : 0;

    /// <summary>The shield bar while it is up, for tests</summary>
    public static RectTransform? ShieldBar => shieldBar != null && shieldBar.activeInHierarchy ? shieldBar.GetComponent<RectTransform>() : null;
    private static float changeStart = -100;
    private static bool subscribed;

    /// <summary>The Vault panel, for tests</summary>
    public static GameObject? Panel => panel != null ? panel : null;

    /// <summary>The amount it shows, for tests</summary>
    public static string? Shown => amount != null ? amount.text : null;

    /// <summary>Whether the Vault, the shield bar, a banner or the payout is still on screen, so the frames after a match put it away</summary>
    public static bool Busy => Flying > 0 || (Panel != null && Panel.activeSelf) || (shieldBar != null && shieldBar.activeSelf) || Banner != null || SeizedLine != null;

    /// <summary>Called every frame</summary>
    public static void Update()
    {
        if (!subscribed)
        {
            subscribed = true;
            GildebloonBrain.CashTaken += OnCashTaken;
            GildebloonBrain.Repossessed += OnRepossessed;
            GildebloonBrain.InterestAdded += OnInterest;
        }

        // The Payout comes as the boss goes: its coins and "+$" play out after the Vault is put away
        UpdateFlights();

        if (!GildebloonBrain.Active)
        {
            if (Panel != null) Panel.SetActive(false);
            if (seizedLine != null) seizedLine.gameObject.SetActive(false);
            if (banner != null) banner.gameObject.SetActive(false);
            if (shieldBar != null) shieldBar.SetActive(false);
            return;
        }

        if (Panel == null)
        {
            var ui = Object.FindObjectOfType<BossUI>();
            if (ui == null || !Build(ui)) return;
        }

        if (BossDisplay() is { } boss) lastBoss = boss.position;

        if (!panel!.activeSelf) panel.SetActive(true);
        Place();
        if (GildebloonBrain.Stolen != amountShown)
        {
            amountShown = GildebloonBrain.Stolen;
            amount!.text = Money(amountShown);
        }
        UpdateToll();
        UpdateShield();

        var age = Time.unscaledTime - changeStart;
        change!.gameObject.SetActive(age < ChangeSeconds);
        if (age < ChangeSeconds) change.alpha = Math.Min(1, (ChangeSeconds - age) / 0.6f);

        UpdateSeizedLine();

        var shown = Time.unscaledTime - bannerStart;
        banner!.gameObject.SetActive(shown < BannerSeconds);
        if (shown < BannerSeconds)
        {
            banner.alpha = Math.Min(1, (BannerSeconds - shown) / 0.5f);
            banner.transform.localScale = Vector3.one * (1 + 0.15f * Math.Max(0, 1 - shown * 4));
        }
    }

    /// <summary>
    /// Keeps the Vault in its row under the shield bar, and a seized tower's line in the row under that. They follow the
    /// boss panel, which slides in, and which the game puts at different heights on narrow and wide screens. The left end
    /// is clear of the shop, the round and the settings button on every screen format, and of the tower menu on either side.
    /// </summary>
    private static void Place()
    {
        if (row == null || canvasRect == null) return;
        var rect = row.rect;
        var corner = canvasRect.InverseTransformPoint(row.TransformPoint(new Vector3(rect.xMin, rect.yMin)));
        if (corner == placedAt) return;
        placedAt = corner;
        var vaultRect = panel!.GetComponent<RectTransform>();
        var size = vaultRect.rect;
        // the shield bar's coin reaches out to the left of it and a little below it
        var x = corner.x - size.height * 0.8f;
        var y = corner.y - size.height * 0.4f;
        vaultRect.localPosition = new Vector3(x + size.width / 2, y - size.height / 2);
        if (seizedLine != null) seizedLine.rectTransform.localPosition = new Vector3(x, y - size.height * 1.5f);
    }

    /// <summary>What the Vault is placed under, the shield bar (or the health bar without one), and where that was then</summary>
    private static RectTransform? row;
    private static Vector3 placedAt;

    private static void UpdateToll()
    {
        if (tollFill != null)
        {
            var left = GildebloonBrain.TollLeft;
            tollFill.fillAmount = 1 - left;
            var color = left * GildebloonBrain.TollSeconds < TollSoonSeconds ? TollSoon : Gold;
            if (tollFill.color != color) tollFill.color = color;
        }

        var lit = Math.Max(0, 1 - (Time.unscaledTime - interestStart) / InterestSeconds);
        var wanted = Color.Lerp(AmountColor, InterestColor, lit);
        if (amount!.color != wanted) amount.color = wanted;
    }

    private static void OnInterest(double interest)
    {
        interestStart = Time.unscaledTime;
        InterestShown++;
    }

    private static void UpdateShield()
    {
        if (shieldBar == null) return;
        var shield = GildebloonBrain.ShieldLeft;
        // After a leak the match is over and the brain, which isn't run again, still has the boss with its shield (#39)
        var up = shield > 0 && GildebloonBrain.ShieldSecondsLeft > 0 && InGame.instance?.bridge?.Simulation?.GameOver != true;
        if (shieldBar.activeSelf != up) shieldBar.SetActive(up);
        if (!up) return;
        shieldFill!.fillAmount = (float) shield;
        // it blinks in its last two seconds
        shieldGold!.color = GildebloonBrain.ShieldSecondsLeft < 2 && Mathf.Repeat(Time.unscaledTime * 4, 1) < 0.5f ? GoldBlink : Gold;
        // Under the game's own bars there (Diamondback's tail, Blastapopoulos's heat, Dreadbloon's armour) when another
        // boss shows one in the same match
        var rect = shieldBar.GetComponent<RectTransform>();
        var below = gameBars.Count(bar => bar != null && bar.activeInHierarchy);
        var at = shieldAt - new Vector2(0, below * rect.rect.height * 1.6f);
        if (rect.anchoredPosition != at) rect.anchoredPosition = at;
    }

    /// <summary>
    /// The shield bar, copied from the game's bar for Diamondback's tail under the skulls: its own look and place, with
    /// gold in it, the Vault's coin for the tail's icon, and no animator, so the game leaves it to us
    /// </summary>
    private static void BuildShield(BossUI ui, UnityEngine.UI.Image? coin)
    {
        shieldBar = null;
        if (ui.tailBar == null || ui.tailBarImg == null) return;
        var tail = ui.tailBar.transform;
        var copy = Object.Instantiate(ui.tailBar, tail.parent, false);
        copy.name = "GildebloonShield";
        copy.transform.SetSiblingIndex(tail.GetSiblingIndex() + 1);
        foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) Object.Destroy(animator);
        Child(copy, "RedFlash")?.SetActive(false);
        Child(copy, "Highlight")?.SetActive(false);
        Child(copy, "FortifiedOFF")?.SetActive(false);
        if (Child(copy, "FortifiedON") is { } icon)
        {
            var image = icon.GetComponent<UnityEngine.UI.Image>();
            if (coin != null && coin.sprite != null) image.sprite = coin.sprite;
            else icon.SetActive(false);
        }

        // Behind the fill, what is used up; inside the mask, plain gold for the tail's scales
        if (Child(copy, "BG")?.GetComponent<UnityEngine.UI.Image>() is { } behind) behind.color = new Color(0.3f, 0.18f, 0.02f);
        shieldFill = copy.transform.Find(Path(ui.tailBarImg.transform, tail))?.GetComponent<UnityEngine.UI.Image>();
        shieldGold = Child(copy, "Texture")?.GetComponent<UnityEngine.UI.Image>();
        if (shieldFill == null || shieldGold == null)
        {
            Object.Destroy(copy);
            return;
        }
        shieldGold.sprite = White();
        shieldGold.color = Gold;
        shieldAt = copy.GetComponent<RectTransform>().anchoredPosition;
        gameBars = [ui.tailBar, ui.heatBar, ui.armourBarContainer];
        copy.SetActive(false);
        shieldBar = copy;
    }

    private static GameObject? Child(GameObject root, string name) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name)?.gameObject;

    /// <summary>The path from <paramref name="root"/> down to <paramref name="t"/>, for Transform.Find in a copy</summary>
    private static string Path(Transform t, Transform root)
    {
        var path = t.name;
        for (var at = t.parent; at != null && at != root; at = at.parent) path = at.name + "/" + path;
        return path;
    }

    /// <summary>The Repossession at a skull, shown big for a moment where Gildebloon isn't</summary>
    private static void OnRepossessed(GildebloonBrain.Repossession repossession)
    {
        if (Panel == null || banner == null) return;
        FillBanner(repossession);
        bannerStart = Time.unscaledTime;
        Repossessions++;

        // On the half of the screen Gildebloon isn't on
        var top = true;
        try
        {
            var display = repossession.Boss.GetUnityDisplayNode();
            if (display != null && Camera.main is { } camera)
                top = camera.WorldToScreenPoint(display.transform.position).y < Screen.height * 0.5f;
        }
        catch (Exception)
        {
            // The boss went with the match
        }

        var height = Canvas().rect.height;
        banner.rectTransform.anchoredPosition = new Vector2(0, height * (top ? 0.22f : -0.24f));
        BannerOnTop = top;
    }

    /// <summary>
    /// Puts what a Repossession took in the banner. Not through its <c>text</c>: there the game turns a text that starts
    /// with an Arabic letter around, lines, <c>&lt;size&gt;</c> and all, and the title ended up at the bottom, cut off.
    /// The mod's Arabic is in the order it shows already (<see cref="GildebloonTexts.Shown"/>), so it is laid out as it is.
    /// </summary>
    public static void FillBanner(GildebloonBrain.Repossession repossession)
    {
        banner!.SetText(BannerText(repossession));
        banner.isRightToLeftText = false;
    }

    /// <summary>Whether the last banner went on the top half of the screen, for tests</summary>
    public static bool BannerOnTop { get; private set; }

    /// <summary>
    /// "Repossession!", and under it, smaller, a line for each thing it took: "-$2,400", "1 tower frozen for 3 s",
    /// "2 Banana Farms locked for 12 s"
    /// </summary>
    public static string BannerText(GildebloonBrain.Repossession repossession) =>
        GildebloonTexts.GildebloonRepossessionTitle.Shown() + "\n<size=60%>" + string.Join("\n", BannerLines(repossession)) + "</size>";

    /// <summary>The banner's lines under its title</summary>
    public static List<string> BannerLines(GildebloonBrain.Repossession repossession)
    {
        var lines = new List<string>();
        if (repossession.Cash > 0) lines.Add("-" + Money(repossession.Cash));
        if (repossession.Frozen == 1) lines.Add(GildebloonTexts.GildebloonTowerFrozen.Shown(GildebloonBrain.FreezeSeconds));
        else if (repossession.Frozen > 1) lines.Add(GildebloonTexts.GildebloonTowersFrozen.Shown(repossession.Frozen, GildebloonBrain.FreezeSeconds));
        if (repossession.Farms == 1) lines.Add(GildebloonTexts.GildebloonFarmLocked.Shown(GildebloonBrain.SeizeSeconds));
        else if (repossession.Farms > 1) lines.Add(GildebloonTexts.GildebloonFarmsLocked.Shown(repossession.Farms, GildebloonBrain.SeizeSeconds));
        return lines;
    }

    /// <summary>The line under the Vault while a seized tower is selected, for tests</summary>
    public static TMP_Text? SeizedLine => seizedLine != null && seizedLine.gameObject.activeSelf ? seizedLine : null;

    /// <summary>Cash the way the game writes the player's own in its language: "$12,345", "$12.345" or "$12 345"</summary>
    public static string Money(double cash) => "$" + CashDisplay.LocalizeAndFormatCash(Math.Round(cash));

    private static TMP_Text? seizedLine;

    /// <summary>A seized tower selected: how long until it is let go</summary>
    private static void UpdateSeizedLine()
    {
        if (seizedLine == null) return;
        var selected = Il2CppAssets.Scripts.Unity.UI_New.InGame.TowerSelectionMenu.TowerSelectionMenu.instance?.selectedTower?.tower;
        var seized = selected == null ? null
            : GildebloonBrain.SeizedNow().Where(entry => entry.Tower != null && entry.Tower.Pointer == selected.Pointer)
                .Select(entry => (float?) entry.SecondsLeft).FirstOrDefault();
        seizedLine.gameObject.SetActive(seized != null);
        if (seized is { } left) seizedLine.text = GildebloonTexts.GildebloonSeizedFor.Shown(Math.Ceiling(left));
    }

    /// <summary>How many Repossessions the HUD showed, for tests</summary>
    public static int Repossessions { get; private set; }

    /// <summary>The Repossession banner while it shows, for tests</summary>
    public static TMP_Text? Banner => banner != null && banner.gameObject.activeSelf ? banner : null;

    private const float BannerSeconds = 3f;
    private static TMP_Text? banner;
    private static float bannerStart = -100;

    /// <summary>It took cash (a Toll, a skull, a Tax Collector) or paid it back (negative)</summary>
    private static void OnCashTaken(double cash)
    {
        if (change != null)
        {
            // what went into the Vault, or came out of it: a Toll and a skull in the same moment as one
            if (Time.unscaledTime - changeStart < SameSeconds && cash >= 0 == changeShown >= 0) changeShown += cash;
            else changeShown = cash;
            change.text = (cash >= 0 ? "+" : "-") + Money(Math.Abs(changeShown));
            change.color = cash >= 0 ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.55f, 0.45f);
            changeStart = Time.unscaledTime;
        }

        CashPop((cash >= 0 ? "-" : "+") + Money(Math.Abs(cash)), cash >= 0 ? new Color(1f, 0.35f, 0.3f) : new Color(0.45f, 1f, 0.4f));
        // a few coins for a small sum, more for a big one; the Payout is a shower
        var coins = cash < 0 ? 14 : Math.Clamp(3 + (int) Math.Log10(Math.Max(1, cash)), 3, 8);
        Fly(coins, cash < 0);
        CashShown++;
    }

    /// <summary>How many thefts and payouts were shown at the cash, for tests</summary>
    public static int CashShown { get; private set; }

    // ---- Coins between the cash and Gildebloon ----

    private sealed class Flight
    {
        public RectTransform Item = null!;
        public float Start, Seconds;
        public bool ToCash, Pop;
        public Vector2 Sway;
    }

    private static readonly List<Flight> Flights = new();
    private static TMP_Text? cashText;
    private static Vector3? lastBoss;

    /// <summary>The coins and "-$700"s on the screen now, for tests</summary>
    public static int Flying => Flights.Count;

    /// <summary>The "-$700"s at the cash now, the oldest first, for tests</summary>
    public static List<TMP_Text> CashPops =>
        Flights.Where(flight => flight.Pop && flight.Item != null).Select(flight => flight.Item.GetComponent<TMP_Text>()).ToList();

    private static Transform? BossDisplay()
    {
        try
        {
            var boss = InGame.instance?.bridge?.Simulation?.map?.spawner?.bossBloonManager?.CurrentBoss;
            return boss != null && Gildebloon.IsGildebloon(boss.bloonModel?.id) ? boss.GetUnityDisplayNode()?.transform : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The game's cash at the top left: the text under the lives and cash that shows a dollar amount</summary>
    internal static TMP_Text? CashText()
    {
        if (cashText != null && cashText.gameObject != null && cashText.isActiveAndEnabled) return cashText;
        var hud = GameObject.Find(BossScreen.LeftHudPath);
        cashText = hud == null ? null
            : hud.GetComponentsInChildren<TMP_Text>().FirstOrDefault(text => text.isActiveAndEnabled && (text.text ?? "").StartsWith("$"));
        return cashText;
    }

    /// <summary>The game's canvas the Vault is on (a C# cast of its Transform fails under Il2Cpp)</summary>
    private static RectTransform? canvasRect;

    private static RectTransform Canvas() => canvasRect!;

    /// <summary>
    /// Whether the Vault is on this match's canvas. Cash can be taken before it is (a Tax Collector leaking right after
    /// the match loads, while the template's pictures still load), and the canvas of an earlier match is destroyed.
    /// </summary>
    private static bool OnMatchCanvas => panel != null && canvasRect != null;

    /// <summary>Where on the canvas a point on the map is</summary>
    private static Vector3? OnCanvas(Vector3 world)
    {
        if (panel == null || Camera.main is not { } camera) return null;
        var canvas = Canvas();
        var screen = camera.WorldToScreenPoint(world);
        var ui = canvas.GetComponentInParent<Canvas>().rootCanvas;
        var uiCamera = ui.renderMode == RenderMode.ScreenSpaceOverlay ? null : ui.worldCamera;
        return RectTransformUtility.ScreenPointToWorldPointInRectangle(canvas, screen, uiCamera, out var point) ? point : null;
    }

    /// <summary>The cash's middle on the canvas</summary>
    private static Vector3? CashPoint() => CashText() is { } text ? text.rectTransform.TransformPoint(text.rectTransform.rect.center) : null;

    private static void CashPop(string text, Color color)
    {
        if (popTemplate == null || !OnMatchCanvas || CashText() is not { } cash || CashPoint() is not { } at) return;
        var made = Object.Instantiate(popTemplate, Canvas(), false);
        made.SetActive(true);
        var item = made.GetComponent<RectTransform>();
        item.position = at;
        var label = made.GetComponent<TMP_Text>();
        label.text = text;
        label.color = color;
        // just under the cash; the ones still there move down a line, the oldest of too many goes
        item.anchoredPosition += new Vector2(0, -cash.rectTransform.rect.height * 0.9f);
        var above = item.anchoredPosition.y;
        var shown = 1;
        for (var i = Flights.Count - 1; i >= 0; i--)
        {
            var older = Flights[i];
            if (!older.Pop || older.Item == null) continue;
            if (++shown > MostPops) older.Seconds = 0;
            above = Math.Min(older.Item.anchoredPosition.y, above - item.rect.height);
            older.Item.anchoredPosition = new Vector2(older.Item.anchoredPosition.x, above);
        }
        Flights.Add(new Flight {Item = item, Start = Time.unscaledTime, Seconds = CashPopSeconds, Pop = true});
    }

    private static void Fly(int coins, bool toCash)
    {
        if (coinTemplate == null || !OnMatchCanvas || CashPoint() == null) return;
        for (var i = 0; i < coins; i++)
        {
            var made = Object.Instantiate(coinTemplate, Canvas(), false);
            made.SetActive(false);
            var sway = UnityEngine.Random.insideUnitCircle * Canvas().rect.height * 0.08f;
            Flights.Add(new Flight
            {
                Item = made.GetComponent<RectTransform>(), Start = Time.unscaledTime + i * (toCash ? 0.05f : 0.07f), Seconds = FlySeconds,
                ToCash = toCash, Sway = sway
            });
        }
    }

    private static void UpdateFlights()
    {
        if (Flights.Count == 0) return;
        if (!OnMatchCanvas)
        {
            Clear();
            return;
        }

        if (BossDisplay() is { } boss) lastBoss = boss.position;
        var bossPoint = lastBoss is { } world ? OnCanvas(world) : null;
        var cashPoint = CashPoint();
        for (var i = Flights.Count - 1; i >= 0; i--)
        {
            var flight = Flights[i];
            var age = Time.unscaledTime - flight.Start;
            if (flight.Item == null || age > flight.Seconds || (!flight.Pop && (bossPoint == null || cashPoint == null)))
            {
                if (flight.Item != null) Object.Destroy(flight.Item.gameObject);
                Flights.RemoveAt(i);
                continue;
            }
            if (age < 0) continue;

            var t = age / flight.Seconds;
            if (flight.Pop)
            {
                // drifts down a little and fades
                var label = flight.Item.GetComponent<TMP_Text>();
                label.alpha = Math.Min(1, (1 - t) * 3);
                flight.Item.anchoredPosition += new Vector2(0, -Time.unscaledDeltaTime * Canvas().rect.height * 0.02f);
                flight.Item.localScale = Vector3.one * (1 + 0.25f * Math.Max(0, 1 - age * 6));
                continue;
            }

            if (!flight.Item.gameObject.activeSelf) flight.Item.gameObject.SetActive(true);
            var from = flight.ToCash ? bossPoint!.Value : cashPoint!.Value;
            var to = flight.ToCash ? cashPoint!.Value : bossPoint!.Value;
            // eased, on a curve out to one side
            var eased = t * t * (3 - 2 * t);
            var bend = Mathf.Sin(t * Mathf.PI);
            flight.Item.position = Vector3.Lerp(from, to, eased);
            flight.Item.anchoredPosition += flight.Sway * bend;
            flight.Item.localScale = Vector3.one * (0.7f + 0.5f * bend);
            flight.Item.localRotation = Quaternion.Euler(0, 0, age * 540);
        }
    }

    private static void Clear()
    {
        foreach (var flight in Flights)
        {
            if (flight.Item != null) Object.Destroy(flight.Item.gameObject);
        }
        Flights.Clear();
    }

    // ---- The template, made once a session ----

    /// <summary>
    /// The HUD made with Mod Helper's components, kept for the session (not drawn), with those components taken off
    /// once its pictures have loaded; each match gets copies. Made again only if the canvas's height changed (another
    /// screen size), which its sizes come from.
    /// </summary>
    private static GameObject? template;
    private static GameObject? panelTemplate, bannerTemplate, seizedTemplate, coinTemplate, popTemplate;
    private static float templateHeight;
    private static bool templateReady;

    /// <summary>How many times the template was made this session, for tests</summary>
    public static int TemplatesMade { get; private set; }

    /// <returns>Whether the template is there to copy: its pictures load over a few frames</returns>
    private static bool Template(float canvasHeight)
    {
        if (template != null && Math.Abs(templateHeight - canvasHeight) > 1)
        {
            Object.Destroy(template);
            template = null;
        }

        if (template == null)
        {
            MakeTemplate(canvasHeight);
            return false;
        }
        if (templateReady) return true;

        // ready once every picture has loaded; then Mod Helper's components come off, and copies are plain Unity
        if (template.GetComponentsInChildren<UnityEngine.UI.Image>(true).Any(image => image.sprite == null)) return false;
        foreach (var component in template.GetComponentsInChildren<ModHelperComponent>(true)) Object.DestroyImmediate(component);
        templateReady = true;
        return true;
    }

    private static void MakeTemplate(float canvasHeight)
    {
        // Mod Helper leaves an empty text asset behind for every component (#235)
        using var leftovers = new ModHelperLeftovers();
        templateReady = false;
        templateHeight = canvasHeight;
        TemplatesMade++;
        template = new GameObject("GildebloonHudTemplate");
        template.AddComponent<RectTransform>();
        template.SetActive(false);
        Object.DontDestroyOnLoad(template);
        var root = template.transform;

        var height = canvasHeight * 0.045f;
        var width = height * 4.2f;
        var vault = ModHelperPanel.Create(new Info(Name, 0, 0, width, height)
        {
            Anchor = new Vector2(0.5f, 0.5f), Pivot = new Vector2(0.5f, 0.5f)
        }, VanillaSprites.MainBGPanelBlue);
        vault.transform.SetParent(root, false);
        var group = vault.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        vault.AddImage(new Info("Coin", -width / 2 + height * 0.6f, 0, height * 0.85f, height * 0.85f), VanillaSprites.GoldenBloonIcon);
        var amountText = vault.AddText(new Info("Amount", height * 0.45f, height * 0.08f, width - height * 1.3f, height * 0.65f), "", height * 0.5f);
        amountText.Text.color = AmountColor;
        ShrinkToFit(amountText.Text);
        var changeText = vault.AddText(new Info("Change", width * 0.5f + height * 1.2f, 0, height * 2.6f, height * 0.8f), "", height * 0.45f);
        ShrinkToFit(changeText.Text);
        changeText.gameObject.SetActive(false);

        // Under the amount, how far it is to the next Toll
        Bar(vault.transform, "TollBack", height * 0.45f, -height * 0.33f, width - height * 1.5f, height * 0.12f, new Color(0.05f, 0.1f, 0.25f, 0.8f));
        var toll = Bar(vault.transform, TollName, height * 0.45f, -height * 0.33f, width - height * 1.5f, height * 0.12f, Gold);
        toll.type = UnityEngine.UI.Image.Type.Filled;
        toll.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
        toll.fillAmount = 0;

        panelTemplate = vault.gameObject;

        // The Repossession banner: a big heading and what it took under it, placed when it shows
        var bannerText = ModHelperText.Create(new Info("Repossession", 0, 0, canvasHeight * 1.4f, height * 5.5f)
        {
            Anchor = new Vector2(0.5f, 0.5f), Pivot = new Vector2(0.5f, 0.5f)
        }, "", height * 1.1f);
        bannerText.transform.SetParent(root, false);
        bannerText.Text.color = new Color(1f, 0.82f, 0.25f);
        bannerText.Text.textWrappingMode = TextWrappingModes.NoWrap;
        // room for É and Å under the line above
        bannerText.Text.lineSpacing = 24;
        bannerText.Text.outlineWidth = 0.25f;
        bannerText.Text.outlineColor = new Color32(70, 40, 0, 255);
        bannerText.Text.raycastTarget = false;
        bannerText.gameObject.SetActive(false);
        bannerTemplate = bannerText.gameObject;

        // A seized tower's time left, under the Vault, where the tower menu doesn't cover it
        var seized = ModHelperText.Create(new Info("GildebloonSeized", 0, 0, canvasHeight * 0.8f, height)
        {
            Anchor = new Vector2(0.5f, 0.5f), Pivot = new Vector2(0, 0.5f)
        }, "", height * 0.6f, TextAlignmentOptions.MidlineLeft);
        seized.transform.SetParent(root, false);
        seized.Text.color = new Color(1f, 0.82f, 0.25f);
        seized.Text.textWrappingMode = TextWrappingModes.NoWrap;
        seized.Text.outlineWidth = 0.2f;
        seized.Text.outlineColor = new Color32(70, 40, 0, 255);
        seized.gameObject.SetActive(false);
        seizedTemplate = seized.gameObject;

        // What the flying coins and the "-$700" at the cash are copied from
        var coin = ModHelperImage.Create(new Info("GildebloonFlyingCoin", height * 0.7f), VanillaSprites.CoinIcon);
        coin.transform.SetParent(root, false);
        coin.Image.raycastTarget = false;
        coinTemplate = coin.gameObject;

        var pop = ModHelperText.Create(new Info("GildebloonCashPop", height * 4, height * 0.9f), "", height * 0.6f);
        pop.transform.SetParent(root, false);
        ShrinkToFit(pop.Text);
        pop.Text.outlineWidth = 0.25f;
        pop.Text.outlineColor = new Color32(40, 20, 0, 255);
        pop.Text.raycastTarget = false;
        popTemplate = pop.gameObject;
    }

    private const string TollName = "Toll";

    private static UnityEngine.UI.Image Bar(Transform parent, string name, float x, float y, float width, float height, Color color)
    {
        var made = new GameObject(name);
        var rect = made.AddComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, y);
        var image = made.AddComponent<UnityEngine.UI.Image>();
        image.sprite = White();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>A plain white picture to colour, one for the session: a new one for each match would pile up</summary>
    private static Sprite White()
    {
        if (white != null) return white;
        var texture = Texture2D.whiteTexture;
        white = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        white.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return white;
    }

    private static Sprite? white;

    /// <summary>An amount on one line, smaller when it is too long for its box instead of cut off: "$999,999,999"</summary>
    private static void ShrinkToFit(TMP_Text text)
    {
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.fontSizeMax = text.fontSize;
        text.fontSizeMin = text.fontSize * 0.4f;
        text.enableAutoSizing = true;
    }

    /// <returns>Whether the HUD is on the match's canvas now; not until the template is ready</returns>
    private static bool Build(BossUI ui)
    {
        var canvas = ui.GetComponentInParent<Canvas>().rootCanvas.GetComponent<RectTransform>();
        if (!Template(canvas.rect.height)) return false;
        canvasRect = canvas;

        panel = Object.Instantiate(panelTemplate!, canvas, false);
        panel.name = Name;
        panel.SetActive(true);
        // Right after the boss panel among the canvas's children, so the tower menus and popups drawn after it cover
        // the Vault like they cover the boss panel, instead of the Vault lying on top of them
        var above = ui.transform;
        while (above.parent != null && above.parent != canvas.transform) above = above.parent;
        if (above.parent == canvas.transform) panel.transform.SetSiblingIndex(above.GetSiblingIndex() + 1);
        amount = panel.transform.Find("Amount").GetComponent<TMP_Text>();
        amountShown = double.NaN;
        change = panel.transform.Find("Change").GetComponent<TMP_Text>();
        tollFill = panel.transform.Find(TollName).GetComponent<UnityEngine.UI.Image>();
        BuildShield(ui, panel.transform.Find("Coin")?.GetComponent<UnityEngine.UI.Image>());

        var bannerCopy = Object.Instantiate(bannerTemplate!, canvas, false);
        bannerCopy.name = "Repossession";
        bannerCopy.transform.SetSiblingIndex(panel.transform.GetSiblingIndex() + 1);
        banner = bannerCopy.GetComponent<TMP_Text>();

        var seizedCopy = Object.Instantiate(seizedTemplate!, canvas, false);
        seizedCopy.name = "GildebloonSeized";
        seizedCopy.transform.SetSiblingIndex(panel.transform.GetSiblingIndex() + 1);
        seizedLine = seizedCopy.GetComponent<TMP_Text>();

        row = shieldBar != null ? shieldBar.GetComponent<RectTransform>() : ui.hpBarImg.rectTransform;
        placedAt = new Vector3(float.NaN, 0);
        Place();
        return true;
    }
}
