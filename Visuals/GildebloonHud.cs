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
/// <item>its Vault in CBC's panel under the boss's health bar (<see cref="FillPanel"/>): a gold coin with what it has stolen, what
/// went in last, and a gauge that fills up until the next Toll, red just before it, so there is time to spend the cash
/// first. The amount lights up as Elite's Interest comes. Under it a selected seized tower's time left;</item>
/// <item>the shield from a skull in CBC's shield bar, in gold (#27);</item>
/// <item>what it takes and pays back, at the player's own cash: "-$700" (or "+$840") under the cash at the top left,
/// and coins flying from the cash to Gildebloon (or back), so it is plain where the money went;</item>
/// <item>the Repossession at a skull: a big "Repossession!" with what it took under it, on the half of the screen
/// Gildebloon isn't on, so it doesn't cover it.</item>
/// </list>
/// The last two are its own, made with Mod Helper's components once, as a template that lasts the session, and copied into each match as plain
/// Unity objects that go with it: Mod Helper's panels and texts are never quite freed, and making a dozen each match
/// kept about 1.2 MB of the game's memory a match (2026-11-22, GildebloonCostTest).
/// </summary>
public static class GildebloonHud
{
    private const float ChangeSeconds = 2.5f;

    /// <summary>How long coins take between the cash and Gildebloon, and how long "-$700" shows at the cash</summary>
    private const float FlySeconds = 0.8f;

    private const float CashPopSeconds = 1.8f;

    /// <summary>How many "-$700" show under each other at the cash at most</summary>
    private const int MostPops = 4;

    /// <summary>The seconds before the next Toll in which the gauge is red</summary>
    private const float TollSoonSeconds = 1.5f;
    private static readonly Color TollSoon = new(1f, 0.35f, 0.25f);

    /// <summary>How long the amount is lit up after Interest came, and since when</summary>
    private const float InterestSeconds = 0.45f;
    private static float interestStart = -100;
    private static readonly Color AmountColor = new(1f, 0.85f, 0.3f), InterestColor = new(0.6f, 1f, 0.45f);

    /// <summary>How many times Interest lit the amount up, for tests</summary>
    public static int InterestShown { get; private set; }

    /// <summary>What went into the Vault last; amounts that come at about the same time are shown as one</summary>
    private static double changeShown;
    private const float SameSeconds = 0.3f;

    private static readonly Color Gold = new(1f, 0.78f, 0.1f);
    private static float changeStart = -100;
    private static bool subscribed;

    /// <summary>Whether a banner or the payout is still on screen, so the frames after a match put it away</summary>
    public static bool Busy => Flying > 0 || Banner != null;

    /// <summary>How the panel, the line about the selected tower and the shield's bar look in this match; CBC shows them</summary>
    public static void SetUp(BossMatchContext context)
    {
        context.Panel.Icon = VanillaSprites.GoldenBloonIcon;
        context.Panel.TowerText = (_, tower) => GildebloonBrain.SeizedNow().Where(entry => entry.Tower.Pointer == tower.Pointer)
            .Select(entry => GildebloonTexts.GildebloonSeizedFor.Told(Math.Ceiling(entry.SecondsLeft))).FirstOrDefault();
        context.ShieldBar.Color = Gold;
        context.ShieldBar.Icon = VanillaSprites.GoldenBloonIcon;
        context.ShieldBar.BlinkSeconds = 2;
        shown = (double.NaN, 0);
        changeStart = interestStart = -100;
    }

    /// <summary>What the panel's text was made from, so it is made only when that changes</summary>
    private static (double Stolen, double Change) shown = (double.NaN, 0);

    /// <summary>The Vault as it is now; called in each simulation frame</summary>
    public static void FillPanel(BossPanel panel)
    {
        panel.Visible = GildebloonBrain.Active;
        if (!panel.Visible) return;

        // what went in shows beside the amount for a moment
        var now = (GildebloonBrain.Stolen, Time.unscaledTime - changeStart < ChangeSeconds && changeShown > 0 ? changeShown : 0);
        if (now != shown)
        {
            shown = now;
            panel.Text = Money(shown.Stolen) + (shown.Change > 0 ? $"  +{Money(shown.Change)}" : "");
        }

        var left = GildebloonBrain.TollLeft;
        panel.Gauge = 1 - left;
        panel.GaugeColor = left * GildebloonBrain.TollSeconds < TollSoonSeconds ? TollSoon : Gold;
        panel.TextColor = Color.Lerp(AmountColor, InterestColor, Math.Max(0, 1 - (Time.unscaledTime - interestStart) / InterestSeconds));
    }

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
            if (banner != null) banner.gameObject.SetActive(false);
            return;
        }

        if (!OnMatchCanvas)
        {
            var ui = Object.FindObjectOfType<BossUI>();
            if (ui == null || !Build(ui)) return;
        }

        if (BossDisplay() is { } boss) lastBoss = boss.position;

        var age = Time.unscaledTime - bannerStart;
        banner!.gameObject.SetActive(age < BannerSeconds);
        if (age < BannerSeconds)
        {
            banner.alpha = Math.Min(1, (BannerSeconds - age) / 0.5f);
            banner.transform.localScale = Vector3.one * (1 + 0.15f * Math.Max(0, 1 - age * 4));
        }
    }

    private static void OnInterest(double interest)
    {
        interestStart = Time.unscaledTime;
        InterestShown++;
    }

    /// <summary>The Repossession at a skull, shown big for a moment where Gildebloon isn't</summary>
    private static void OnRepossessed(GildebloonBrain.Repossession repossession)
    {
        if (banner == null) return;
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

    /// <summary>Cash the way the game writes the player's own in its language: "$12,345", "$12.345" or "$12 345"</summary>
    public static string Money(double cash) => "$" + CashDisplay.LocalizeAndFormatCash(Math.Round(cash));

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
        // what went into the Vault: a Toll and a skull in the same moment as one
        if (Time.unscaledTime - changeStart < SameSeconds && cash >= 0 == changeShown >= 0) changeShown += cash;
        else changeShown = cash;
        changeStart = Time.unscaledTime;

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

    /// <summary>The game's canvas the banner is on (a C# cast of its Transform fails under Il2Cpp)</summary>
    private static RectTransform? canvasRect;

    private static RectTransform Canvas() => canvasRect!;

    /// <summary>
    /// Whether the banner is on this match's canvas. Cash can be taken before it is (a Tax Collector leaking right after
    /// the match loads, while the template's pictures still load), and the canvas of an earlier match is destroyed.
    /// </summary>
    private static bool OnMatchCanvas => banner != null && canvasRect != null;

    /// <summary>Where on the canvas a point on the map is</summary>
    private static Vector3? OnCanvas(Vector3 world)
    {
        if (!OnMatchCanvas || Camera.main is not { } camera) return null;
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
    private static GameObject? bannerTemplate, coinTemplate, popTemplate;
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

        // Right after the boss panel among the canvas's children, so the tower menus and popups drawn after it cover the banner
        // like they cover the boss panel
        var above = ui.transform;
        while (above.parent != null && above.parent != canvas.transform) above = above.parent;
        var bannerCopy = Object.Instantiate(bannerTemplate!, canvas, false);
        bannerCopy.name = "Repossession";
        if (above.parent == canvas.transform) bannerCopy.transform.SetSiblingIndex(above.GetSiblingIndex() + 1);
        banner = bannerCopy.GetComponent<TMP_Text>();
        return true;
    }
}
