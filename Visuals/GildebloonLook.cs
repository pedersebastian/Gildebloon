using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BTD_Mod_Helper;
using BTD_Mod_Helper.Extensions;
using Il2CppAssets.Scripts.Simulation.Bloons;
using Il2CppAssets.Scripts.Unity.UI_New.InGame;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GildebloonMod;

/// <summary>
/// Gildebloon's own look (#25): the gold vault-blimp, built from the layout in Bundles/gildebloon.layout.json and the
/// textures in Images/ (both made by UnityProject's BuildGildebloon), takes the place of the Bloonarius body its
/// models come with. Its parts are moved here, looked up by name: the dial spins, the coins circle it, the money bags
/// shrink as its health goes, the vault door bursts open with a spray of coins at each skull, and it bursts into coins
/// when it is beaten. Its Tax Collectors get a small gold vault of their own in place of the MOAB or BFB.
/// <br/>
/// No part of the body it replaces may show (#25). The game's animations turn the body's parts back on as it takes
/// damage, so they are kept from drawing with <c>forceRenderingOff</c>, which the animations leave alone, and checked
/// every frame. If the layout or the textures are missing, the Bloonarius body is tinted gold instead.
/// </summary>
public static class GildebloonLook
{
    public const string LayoutResource = "Gildebloon.gildebloon.layout.json";
    public const string RootName = "GildebloonLook";

    /// <summary>How wide the look is in its own units: its ring of coins</summary>
    public const float ModelWidth = 3.8f;

    /// <summary>How wide it is on the map, in the game's units: about as wide as Bloonarius</summary>
    public const float MapWidth = 45;

    /// <summary>How long a Tax Collector's hull is in the look's units</summary>
    private const float CollectorModelLength = 2.7f;

    /// <summary>How long a Tax Collector is on the map, about as long as the MOAB, BFB or ZOMG it replaces</summary>
    private static float CollectorLength(Bloon bloon) => Gildebloon.CollectorKind(bloon.bloonModel?.id)?.Length ?? 42.4f;

    /// <summary>How wide a Tax Collector is on the map, and how far its middle is ahead: the bloon it replaces</summary>
    private static (float Width, float Middle) CollectorShape(Bloon bloon) =>
        Gildebloon.CollectorKind(bloon.bloonModel?.id) is { } kind ? (kind.Width, kind.Middle) : (25.9f, 0);

    /// <summary>The mutator the game gives bloons a boss sends, which dresses them in the boss's skin</summary>
    public static string BossSkinMutator => CbcApi.BossSkinMutator;

    /// <summary>The textures the parts get, by the start of their mesh's name ("Gold_Coin" gets Gold)</summary>
    private static readonly string[] TextureNames = {"Gold", "GoldElite", "Iron", "IronElite", "Sack"};

    private static readonly Dictionary<string, Texture2D> Textures = new();

    /// <summary>Materials made in the game for the textures, kept for the session</summary>
    private static readonly Dictionary<string, Material> Materials = new();

    private static bool loaded;
    /// <summary>The parts of each look ("Gildebloon", "GildebloonElite") from Bundles/gildebloon.layout.json</summary>
    private static readonly Dictionary<string, Newtonsoft.Json.Linq.JArray> Layouts = new();

    private static readonly Dictionary<string, Mesh> Meshes = new();

    /// <summary>Why the model isn't used, or null when it is</summary>
    public static string? Problem { get; private set; }

    private sealed class Shown
    {
        public Bloon Bloon = null!;
        public bool Collector;
        public IntPtr Graphic;
        public GameObject? GraphicObject;
        public GameObject? Look;
        public readonly List<Renderer> Hidden = new();
        public int Frames;
        public Transform? Dial, Door, Ring, BagLeft, BagRight;
        public Vector3 BagScale, DoorPosition;
        public int Skulls;
        public float BurstStart = -100;

        /// <summary>How long its end has played: by the game's time, or by the clock once the match is over</summary>
        public float EndAge;

        /// <summary>
        /// Where the look was in the last frame its bloon was alive. The game puts a gone bloon's display far off the map
        /// (x = -3000) before the look sees that it is gone (#51)
        /// </summary>
        public Vector3 LastPosition;
        public Quaternion LastRotation = Quaternion.identity;

        /// <summary>A Tax Collector with the gold MOAB modelled in Blender for its look</summary>
        public bool ModelledCollector;

        /// <summary>What a modelled Tax Collector's coins fly in, or null</summary>
        public Transform? Coins;
        public readonly List<(Transform Coin, Vector3 Velocity)> Spray = new();
        public bool Tinted;

        /// <summary>The body modelled in Blender, when it is the one shown (<see cref="GildebloonBody"/>)</summary>
        public GildebloonBody.Instance? Body;
        public float NextIdle, LastAcidNear = -100, NextAcidLook, NextTowerLook;
        public bool AcidTowers;
        public readonly GildebloonHits Hits = new();
        public int Dashes;
        public bool Armoured;

        /// <summary>The game's effects of towers on the boss under its display (Bloonarius's), once found</summary>
        public Transform? Overlays;

        /// <summary>Bloonarius's rig once it is shrunk (<see cref="FitOverlays"/>), and how it was before</summary>
        public Transform? Rig;
        public Vector3 RigScale, RigPosition;

        /// <summary>The game's overlays that coat the boss, found once, and whether each was on last frame</summary>
        public List<(GameObject Overlay, string Coat)>? CoatOverlays;
        public readonly HashSet<string> CoatsOn = new();
    }

    /// <summary>
    /// How often the body is looked through for the game's parts to keep from drawing, once it has settled: every frame
    /// for its first frames, while the game builds its display, then every so many. Looking through all of a boss's
    /// renderers every frame took about 0.4 ms (2026-11-22); the game seldom adds one later.
    /// </summary>
    private const int SettleFrames = 30, HideEvery = 15;

    /// <summary>The group the game shows towers' effects on a boss in (glue, sticky bombs, fire...)</summary>
    public const string OverlaysName = "BloonariusOverlays";

    /// <summary>
    /// The game's effects that coat the whole boss, shaped for Bloonarius's long body, and the coat on Gildebloon's own
    /// body shown in their place (2026-11-22: no scaling laid them tight on its round hull). The rest (sticky bombs,
    /// dynamite, drones, MOAB Maim, the Skywarden's...) are the game's own on the shrunk rig.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Coats = new Dictionary<string, string>
    {
        ["BloonariusGlueBasic"] = "GlueBasic", ["BloonariusGlueDissolve"] = "GlueDissolve",
        ["BloonariusGlueStronger"] = "GlueStronger", ["BloonariusGlueStrongerDot"] = "GlueStrongerDot",
        ["BloonariusUnstableConcoction"] = "UnstableConcoction", ["BloonariusFire"] = "Fire",
        ["BloonariusLaserShockEffect"] = "LaserShock"
    };

    /// <summary>Shows Gildebloon's own coats while the game's are on, and keeps the game's coats from drawing</summary>
    private static void ShowCoats(Shown look)
    {
        if (look.Body is not { } body || look.Overlays is not { } overlays) return;
        if (look.CoatOverlays == null)
        {
            look.CoatOverlays = new List<(GameObject, string)>();
            for (var i = 0; i < overlays.childCount; i++)
            {
                var overlay = overlays.GetChild(i);
                if (Coats.TryGetValue(overlay.name, out var coat)) look.CoatOverlays.Add((overlay.gameObject, coat));
            }
        }

        // the game's coat is kept from drawing when it comes on, and again whenever the body is looked through
        var settling = look.Frames <= SettleFrames || look.Frames % HideEvery == 0;
        foreach (var (overlay, coat) in look.CoatOverlays)
        {
            var on = overlay.activeSelf;
            var was = look.CoatsOn.Contains(coat);
            if (on != was)
            {
                if (on) look.CoatsOn.Add(coat);
                else look.CoatsOn.Remove(coat);
                if (body.Coats.TryGetValue(coat, out var own)) own.SetActive(on);
            }
            if (!on || was && !settling) continue;
            foreach (var renderer in overlay.GetComponentsInChildren<Renderer>())
            {
                if (renderer.forceRenderingOff) continue;
                renderer.forceRenderingOff = true;
                look.Hidden.Add(renderer);
            }
        }
    }

    /// <summary>Gildebloon's own coats shown now, for tests</summary>
    public static List<string> CoatsShown =>
        Boss?.Body?.Coats.Where(entry => entry.Value != null && entry.Value.activeSelf).Select(entry => entry.Key).OrderBy(name => name).ToList() ?? [];

    /// <summary>
    /// The game puts towers' effects on a boss by its overlay class, and Gildebloon's is Bloonarius's (made from it): a
    /// glue coat, sticky bombs, fire, laser shock... shaped and placed for Bloonarius's body, which is about twice
    /// Gildebloon's (measured 2026-11-22 in the display's space: 68.8 x 61.9 x 71.0 around (5.4, 2.8, 1.1), Gildebloon's
    /// hull 31.2 x 25.6 x 38.2 around its middle). So Bloonarius's hidden rig, the effects with it, is shrunk onto
    /// Gildebloon, a little bigger than its hull and its middle so its coats lie on the hull, not in it: shrunk to the
    /// hull's size, the glue and the sticky bomb were inside the hull and didn't show.
    /// </summary>
    internal static readonly Vector3 OverlayScale = new(0.58f, 0.62f, 0.66f);

    internal static readonly Vector3 OverlayOffset = new(-3.1f, 0f, -0.75f);

    /// <summary>Shrinks Bloonarius's rig onto Gildebloon, every frame: the game may put it back</summary>
    private static void FitOverlays(Shown look, GameObject graphic)
    {
        if (look.Body == null || Overlays(look, graphic)?.parent is not { } rig) return;
        if (look.Rig == null)
        {
            look.Rig = rig;
            look.RigScale = rig.localScale;
            look.RigPosition = rig.localPosition;
        }
        if (rig.localScale != OverlayScale) rig.localScale = OverlayScale;
        if (rig.localPosition != OverlayOffset) rig.localPosition = OverlayOffset;
    }

    /// <summary>
    /// Puts Bloonarius's rig back as it was, when the look comes off: the game gives the display to the next boss that
    /// uses it (a Bloonarius at tier 6 after Gildebloon at tier 5), whose animator takes the size it finds as the rig's
    /// own and goes back to it once the arrival is over, some 3 s in (#42)
    /// </summary>
    private static void UnfitOverlays(Shown look)
    {
        if (look.Rig == null) return;
        look.Rig.localScale = look.RigScale;
        look.Rig.localPosition = look.RigPosition;
        look.Rig = null;
    }

    /// <summary>Whether Gildebloon shows the game's effects of towers on it now, and how many are on, for tests</summary>
    public static int OverlaysOn
    {
        get
        {
            var overlays = Boss?.Overlays;
            if (overlays == null) return 0;
            var on = 0;
            for (var i = 0; i < overlays.childCount; i++)
            {
                if (overlays.GetChild(i).gameObject.activeSelf) on++;
            }
            return on;
        }
    }

    private static Transform? Overlays(Shown look, GameObject graphic)
    {
        if (look.Overlays != null) return look.Overlays;
        foreach (var transform in graphic.GetComponentsInChildren<Transform>(true))
        {
            if (transform.name != OverlaysName) continue;
            look.Overlays = transform;
            break;
        }
        return look.Overlays;
    }

    /// <summary>The looks on the bloons alive, by the bloon</summary>
    private static readonly Dictionary<IntPtr, Shown> Looks = new();

    /// <summary>The boss's look, while one is alive</summary>
    private static Shown? Boss => Looks.Values.FirstOrDefault(look => !look.Collector);

    /// <summary>
    /// Bodies of bloons that are gone, still hidden while the game plays their end on them; drawn again once the game
    /// puts the display away for the next bloon that uses it
    /// </summary>
    private static readonly List<(GameObject Graphic, List<Renderer> Hidden, float Until)> Leaving = new();

    /// <summary>The longest a gone bloon's body stays hidden, for its end to play</summary>
    private const float LeavingSeconds = 6;

    /// <summary>Looks bursting into coins after their bloon was beaten</summary>
    private static readonly List<Shown> Bursts = new();

    private const float BurstSeconds = 1.4f;

    /// <summary>What a modelled Tax Collector's coins fly in, beside its parts</summary>
    private const string CoinsName = "Coins";

    /// <summary>The longest a modelled body plays its end (Death or Escape, then Payout) after its bloon is gone</summary>
    private const float BodyEndSeconds = 8;

    /// <summary>Bosses whose Spawn has played, so a new display for the same bloon doesn't play it again</summary>
    private static readonly HashSet<IntPtr> Spawned = new();

    /// <summary>A Toll or a Tax Collector's leak not yet shown, how much; and when a payout came, for the body's end</summary>
    private static double pendingToll;
    private static float payoutAt = -100;
    private static int pendingInterest;
    private static bool listening;

    /// <summary>A Toll at least this big makes it smug afterwards (<c>IdleSmug</c>)</summary>
    private const double SmugToll = 250;

    /// <summary>How many times a hit tarnished it (TarnishHit played), for tests</summary>
    public static int TarnishHits { get; private set; }

    /// <summary>How near the boss an acid tower's projectile counts as hitting it, in the game's units</summary>
    private const float AcidReach = 60;

    /// <summary>How long after acid was at the boss a hit counts as its</summary>
    private const float AcidSeconds = 0.3f;

    /// <summary>
    /// How often the projectiles are looked through for acid, and the towers for one that throws it: with 1,000
    /// projectiles out a look takes about 1.5 ms (#44). In real time, so fast forward doesn't look more often.
    /// </summary>
    private const float AcidLookSeconds = 0.1f, TowerLookSeconds = 0.5f;

    /// <summary>Per projectile model, whether it carries Tarnish (<see cref="Gildebloon.Tarnish"/>)</summary>
    private static readonly Dictionary<IntPtr, bool> AcidModels = new();

    /// <summary>The animation the boss's modelled body played last, for tests</summary>
    public static string? LastAnimation => Boss?.Body?.Player.LastPlayed;

    /// <summary>The animation playing over the base loop now (null when none), and the base loop, for tests</summary>
    public static string? CurrentAnimation => Boss?.Body?.Player.Current;

    public static string? BaseAnimation => Boss?.Body?.Player.Base;

    /// <summary>How big the shell of the shield is on the boss, 0 when it isn't there, for tests</summary>
    public static float ShellScale => Boss?.Body?.Player.ShellScale ?? 0;

    /// <summary>The look on the Gildebloon alive, for tests</summary>
    public static GameObject? Look => Boss?.Look;

    /// <summary>Whether the Gildebloon alive is tinted gold because the model couldn't be loaded, for tests</summary>
    public static bool Tinted => Boss?.Tinted ?? false;

    /// <summary>How many Tax Collectors have their own look now, for tests</summary>
    public static int CollectorLooks => Looks.Values.Count(look => look.Collector && look.Look != null);

    /// <summary>How many looks burst into coins, for tests</summary>
    public static int BurstCount { get; private set; }

    /// <summary>
    /// The looks playing their end now, for tests: the animation (null for a Tax Collector's burst), where it is, how many
    /// coins fly from it and how big its first part still is
    /// </summary>
    public static List<(string? Animation, Vector3 Position, int Coins, float PartScale)> Ends =>
        Bursts.Where(look => look.Look != null).Select(look => (look.Body?.Player.Current, look.Look!.transform.position,
            look.Spray.Count, look.Look.transform.childCount > 0 ? look.Look.transform.GetChild(0).localScale.x : 0)).ToList();

    /// <summary>How many body parts the game turned back on and were hidden again, for tests</summary>
    public static int BodyShownAgain { get; private set; }

    /// <summary>Whether there is something of the look left to put away, which the frames after a match do</summary>
    public static bool Busy => Looks.Count > 0 || Leaving.Count > 0 || Bursts.Count > 0;

    /// <summary>Called every frame, also after the match while something is left to put away</summary>
    public static void Update(bool inMatch)
    {
        var sim = InGame.instance?.bridge?.Simulation;
        if (!inMatch || sim == null)
        {
            ClearAll();
            return;
        }

        var alive = new HashSet<IntPtr>();
        var boss = sim.map?.spawner?.bossBloonManager?.CurrentBoss;
        if (boss != null && Gildebloon.IsGildebloon(boss.bloonModel?.id) && boss.health > 0 && !boss.IsDestroyed)
        {
            Track(boss, false, alive);
        }

        foreach (var look in Looks.Values.Where(look => look.Collector).ToList())
        {
            if (!look.Bloon.IsDestroyed && IsCollector(look.Bloon)) Track(look.Bloon, true, alive);
        }

        // New ones: going through every bloon each frame took 0.4 ms with hundreds of them out (#44)
        if (Time.unscaledTime >= nextCollectorLook)
        {
            nextCollectorLook = Time.unscaledTime + CollectorLookSeconds;
            FindCollectors(alive);
        }

        foreach (var key in Looks.Keys.Where(key => !alive.Contains(key)).ToList())
        {
            Finish(Looks[key], true);
            Looks.Remove(key);
        }

        UpdateLeaving();
        UpdateBursts();
    }

    /// <summary>How often the bloons are looked through for new Tax Collectors, in real time</summary>
    private const float CollectorLookSeconds = 0.05f;

    private static float nextCollectorLook;

    private static void FindCollectors(HashSet<IntPtr> alive)
    {
        foreach (var bloon in InGame.instance!.GetBloons())
        {
            if (bloon != null && IsCollector(bloon) && !bloon.IsDestroyed && !alive.Contains(bloon.Pointer)) Track(bloon, true, alive);
        }
    }

    /// <summary>Per bloon model, whether it is a Tax Collector's: reading each bloon's id every frame is slow (#44)</summary>
    private static readonly Dictionary<IntPtr, bool> CollectorModels = new();

    private static bool IsCollector(Bloon bloon)
    {
        var model = bloon.bloonModel;
        if (model == null) return false;
        if (!CollectorModels.TryGetValue(model.Pointer, out var collector))
            CollectorModels[model.Pointer] = collector = Gildebloon.IsCollector(model.id);
        return collector;
    }

    private static void Track(Bloon bloon, bool collector, HashSet<IntPtr> alive)
    {
        alive.Add(bloon.Pointer);
        // A Tax Collector is sent with the skin of the boss Gildebloon is made from; it has its own look
        if (collector && !Looks.ContainsKey(bloon.Pointer)) bloon.RemoveMutatorsById(BossSkinMutator);

        var graphic = bloon.GetUnityDisplayNode();
        Looks.TryGetValue(bloon.Pointer, out var look);
        if (graphic == null) return;

        if (look == null || look.Graphic != graphic.Pointer)
        {
            if (look != null)
            {
                Finish(look, false);
                Looks.Remove(bloon.Pointer);
            }

            look = new Shown {Bloon = bloon, Collector = collector, Graphic = graphic.Pointer, GraphicObject = graphic.gameObject};
            // The game builds a new display over a few frames; the look waits until it has its parts
            if (!Attach(look, graphic.gameObject, Gildebloon.IsElite(bloon.bloonModel.id))) return;
            Looks[bloon.Pointer] = look;
            // after the skull's Repossession, which sends them
            if (collector) Boss?.Body?.Player.Queue("Dispatch");
        }

        look.Frames++;
        if (look.Look != null && (look.Frames <= SettleFrames || look.Frames % HideEvery == 0)) HideBody(look, graphic.gameObject);
        FitOverlays(look, graphic.gameObject);
        ShowCoats(look);
        if (!collector) Animate(look, bloon);
        if (look.Look != null)
        {
            look.LastPosition = look.Look.transform.position;
            look.LastRotation = look.Look.transform.rotation;
        }
    }

    /// <summary>
    /// Keeps every part of the body that isn't the look from drawing, also the ones the game added or turned back on
    /// since the last frame
    /// </summary>
    private static void HideBody(Shown look, GameObject graphic)
    {
        var root = look.Look!.transform;
        var overlays = look.Body != null ? Overlays(look, graphic) : null;
        foreach (var renderer in graphic.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.forceRenderingOff || renderer.transform.IsChildOf(root)) continue;
            // what towers put on the boss (glue, sticky bombs, fire...) shows on Gildebloon too
            if (overlays != null && renderer.transform.IsChildOf(overlays)) continue;
            renderer.forceRenderingOff = true;
            look.Hidden.Add(renderer);
            if (look.Frames > 1) BodyShownAgain++;
        }
    }

    /// <summary>Whether the bloon has its look on now, for tests</summary>
    public static bool HasLook(Bloon bloon) => Looks.TryGetValue(bloon.Pointer, out var look) && look.Look != null;

    /// <summary>Whether a part of the body the look replaces draws now, for tests</summary>
    public static bool BodyShows(Bloon bloon)
    {
        var graphic = bloon.GetUnityDisplayNode();
        if (graphic == null) return false;
        Looks.TryGetValue(bloon.Pointer, out var look);
        var root = look?.Look != null ? look.Look.transform : null;
        return graphic.GetComponentsInChildren<Renderer>(true).Any(r =>
            r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy && (root == null || !r.transform.IsChildOf(root)));
    }

    /// <summary>
    /// Where renderers drawing now belong to Bloonarius (by their object, mesh or material), for tests
    /// </summary>
    public static List<string> BloonariusShowing()
    {
        var found = new List<string>();
        foreach (var renderer in Object.FindObjectsOfType<Renderer>())
        {
            if (!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy || IsOurs(renderer.transform)) continue;
            var material = renderer.sharedMaterial;
            var mesh = renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            var names = $"{renderer.name} {(material != null ? material.name : "")} {(mesh != null ? mesh.name : "")} {PathOf(renderer.transform)}";
            if (names.Contains("Bloonarius", StringComparison.OrdinalIgnoreCase)) found.Add(PathOf(renderer.transform));
        }
        return found;
    }

    /// <summary>Whether a part is one of the mod's own: a look or the pile of money</summary>
    private static bool IsOurs(Transform transform)
    {
        for (var t = transform; t != null; t = t.parent)
        {
            if (t.name.StartsWith(RootName) || t.name == GildebloonMapLook.PileName) return true;
        }
        return false;
    }

    private static string PathOf(Transform transform)
    {
        var parts = new List<string>();
        for (var t = transform; t != null && parts.Count < 6; t = t.parent) parts.Add(t.name);
        parts.Reverse();
        return string.Join("/", parts);
    }

    /// <returns>Whether the look is on; false while the display has no parts yet</returns>
    private static bool Attach(Shown look, GameObject graphic, bool elite)
    {
        var renderers = graphic.GetComponentsInChildren<Renderer>(true).Where(r => !r.forceRenderingOff).ToList();
        if (renderers.Count == 0) return false;
        if (!loaded) Load();
        if (!look.Collector && GildebloonBody.Ready && GildebloonBody.Build(graphic.transform, elite, MapWidth) is { } body)
        {
            look.Body = body;
            look.Look = body.Root;
            HideBody(look, graphic);
            look.Skulls = SkullsPassed(look.Bloon);
            look.Dashes = GildebloonBrain.Dashes;
            look.Armoured = GildebloonBrain.Armour(look.Bloon) > 0;
            if (look.Armoured) body.Player.HoldShell();
            look.Hits.Start(HealthShare(look.Bloon));
            look.NextIdle = Time.time + 8;
            if (Spawned.Add(look.Bloon.Pointer)) body.Player.Play(elite ? "EliteSpawn" : "Spawn");
            return true;
        }

        // A Tax Collector: the gold MOAB Gildebloon sends out in Dispatch, when the modelled body loaded
        if (look.Collector && GildebloonBody.BuildCollector(graphic.transform, CollectorLength(look.Bloon), CollectorShape(look.Bloon).Width,
                CollectorShape(look.Bloon).Middle) is { } collector)
        {
            look.Look = collector;
            look.ModelledCollector = true;
            HideBody(look, graphic);
            return true;
        }

        // A Tax Collector is always the bright gold one, Elite's only bigger
        var layout = Layouts.TryGetValue(elite && !look.Collector ? "GildebloonElite" : "Gildebloon", out var own) ? own
            : Layouts.TryGetValue("Gildebloon", out var normal) ? normal : null;
        if (Problem != null || layout == null)
        {
            Tint(look, renderers);
            return true;
        }

        var instance = Build(layout, graphic.transform);
        var parts = instance.GetComponentsInChildren<Renderer>(true);
        if (parts.Length == 0)
        {
            Object.Destroy(instance);
            Tint(look, renderers);
            return true;
        }

        // The parts get materials made here, from the body's own material where it has one, so they are lit like the
        // game's bloons
        var template = renderers.Select(r => r.sharedMaterial).FirstOrDefault(m => m != null);
        foreach (var renderer in parts)
        {
            var mesh = renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            var key = mesh == null ? "Gold" : mesh.name.Split('_')[0];
            renderer.sharedMaterial = MaterialFor(key, template);
        }

        // As wide on the map as Bloonarius, centred on the bloon. The body's own bounds can't be used: its 70-odd
        // meshes include parts far outside it. The look is ModelWidth wide in its own units. A Tax Collector is a
        // small vault, the hull and its door, as long as the MOAB or BFB it replaces.
        var scale = graphic.transform.lossyScale.x;
        var size = MapWidth / ModelWidth;
        if (look.Collector)
        {
            foreach (var name in new[] {"BagLeft", "BagRight", "CoinRing", "Dial"})
            {
                if (Find(instance, name) is { } part) Object.DestroyImmediate(part.gameObject);
            }
            size = CollectorLength(look.Bloon) / CollectorModelLength;
            instance.name = RootName + "Collector";
        }
        if (scale > 0) instance.transform.localScale = Vector3.one * (size / scale);
        instance.transform.localPosition = Vector3.zero;

        look.Look = instance;
        HideBody(look, graphic);
        look.Dial = Find(instance, "Dial");
        look.Door = Find(instance, "VaultDoor");
        look.Ring = Find(instance, "CoinRing");
        look.BagLeft = Find(instance, "BagLeft");
        look.BagRight = Find(instance, "BagRight");
        if (look.BagLeft != null) look.BagScale = look.BagLeft.localScale;
        if (look.Door != null) look.DoorPosition = look.Door.localPosition;
        if (!look.Collector) look.Skulls = SkullsPassed(look.Bloon);
        return true;
    }

    /// <summary>
    /// Takes a look off its bloon. When the bloon is gone it bursts into coins where it was, and the body stays hidden
    /// while the game plays its end; when only its display changed, the old display gets its parts back.
    /// </summary>
    private static void Finish(Shown look, bool gone)
    {
        try
        {
            if (look.Look != null)
            {
                // Gone: it bursts where it was, on the map, also when the game put its display away at once
                if (gone && look.Body != null)
                {
                    LeaveOnMap(look, look.Look);
                    look.Body.Player.Play(Leaked(look.Bloon) ? "Escape" : "Death");
                    Spawned.Remove(look.Bloon.Pointer);
                    Bursts.Add(look);
                    BurstCount++;
                }
                else if (gone)
                {
                    LeaveOnMap(look, look.Look);
                    foreach (var (coin, _) in look.Spray)
                    {
                        if (coin != null) Object.Destroy(coin.gameObject);
                    }
                    look.Spray.Clear();
                    Spray(look, look.Collector ? 10 : 24);
                    Bursts.Add(look);
                    BurstCount++;
                }
                else Object.Destroy(look.Look);
            }

            UnfitOverlays(look);
            if (gone && look.GraphicObject != null)
            {
                Leaving.Add((look.GraphicObject, new List<Renderer>(look.Hidden), Time.realtimeSinceStartup + LeavingSeconds));
            }
            else Restore(look.Hidden);
            if (look.Tinted && look.GraphicObject != null)
            {
                foreach (var renderer in look.GraphicObject.GetComponentsInChildren<Renderer>(true)) renderer.SetPropertyBlock(null);
            }
        }
        catch (Exception)
        {
            // The display went with the match
        }
    }

    /// <summary>Takes the look of a gone bloon off its display and puts it back where the bloon was last on the map</summary>
    private static void LeaveOnMap(Shown look, GameObject root)
    {
        root.transform.SetParent(BossScreen.MapRoot(), true);
        root.transform.SetPositionAndRotation(look.LastPosition, look.LastRotation);
        look.BurstStart = Time.time;
        look.EndAge = 0;
    }

    private static void UpdateLeaving()
    {
        for (var i = Leaving.Count - 1; i >= 0; i--)
        {
            var (graphic, hidden, until) = Leaving[i];
            try
            {
                // Still out and in time: also what the game adds for the end stays hidden. Put away (inactive) or past
                // the time: the parts come back for the next bloon that uses the display.
                if (graphic != null && graphic.activeInHierarchy && Time.realtimeSinceStartup < until)
                {
                    foreach (var renderer in graphic.GetComponentsInChildren<Renderer>(true))
                    {
                        if (renderer.forceRenderingOff) continue;
                        renderer.forceRenderingOff = true;
                        hidden.Add(renderer);
                    }
                    continue;
                }
                Restore(hidden);
            }
            catch (Exception)
            {
                // The display went with the match
            }
            Leaving.RemoveAt(i);
        }
    }

    private static void UpdateBursts()
    {
        // A leak ends the match and the game's time stands still, but Escape still plays (#51). Time.deltaTime has the
        // speed of fast forward in it already (#38), here and in every other animation
        var over = Time.timeScale <= 0 && InGame.instance?.bridge?.Simulation?.GameOver == true;
        var delta = over ? Time.unscaledDeltaTime : Time.deltaTime;
        for (var i = Bursts.Count - 1; i >= 0; i--)
        {
            var look = Bursts[i];
            look.EndAge += delta;
            var age = look.EndAge;
            if (look.Body != null && look.Look != null)
            {
                if (PlayEnd(look, age, delta)) continue;
                Object.Destroy(look.Look);
                Bursts.RemoveAt(i);
                continue;
            }

            if (look.Look == null || age > BurstSeconds)
            {
                if (look.Look != null) Object.Destroy(look.Look);
                Bursts.RemoveAt(i);
                continue;
            }

            // The vault flies apart: its parts shrink away while the coins fly out
            var shrink = Math.Max(0.05f, 1 - delta * 2.5f);
            if (look.ModelledCollector)
            {
                var root = look.Look.transform;
                for (var child = 0; child < root.childCount; child++)
                {
                    var part = root.GetChild(child);
                    if (part.name != CoinsName) part.localScale *= shrink;
                }
            }
            else
            {
                foreach (var name in new[] {"Hull", "VaultDoor", "Dial", "BagLeft", "BagRight", "CoinRing"})
                {
                    if (Find(look.Look, name) is { } part) part.localScale *= shrink;
                }
            }
            MoveSpray(look, delta, BurstSeconds);
        }
    }

    /// <summary>
    /// Plays a gone modelled body's end: Death or Escape, and after Death the Payout once the brain paid out. False
    /// once it has played (or took too long), to take it away.
    /// </summary>
    private static bool PlayEnd(Shown look, float age, float delta)
    {
        if (age > BodyEndSeconds) return false;
        var player = look.Body!.Player;
        if (player.LastPlayed == "Death" && payoutAt >= look.BurstStart - 1)
        {
            payoutAt = -100;
            player.Queue("Payout");
        }

        player.Advance(delta);
        GildebloonBody.Apply(look.Body);
        if (!player.Finished) return true;
        // After Death, a moment for a payout to come (it isn't paid when a lower tier was beaten before)
        return player.LastPlayed == "Death" && age < 5f;
    }

    private static void Restore(List<Renderer> hidden)
    {
        foreach (var renderer in hidden)
        {
            if (renderer != null) renderer.forceRenderingOff = false;
        }
        hidden.Clear();
    }

    /// <summary>
    /// Takes every look off, at the end of a match and as one starts: a restart or a retry goes straight to the next, and
    /// an end still playing would be seen on its map
    /// </summary>
    internal static void ClearAll()
    {
        Spawned.Clear();
        AcidModels.Clear();
        CollectorModels.Clear();
        pendingToll = 0;
        pendingInterest = 0;
        if (Looks.Count == 0 && Leaving.Count == 0 && Bursts.Count == 0) return;
        foreach (var look in Looks.Values) Finish(look, false);
        Looks.Clear();
        foreach (var (_, hidden, _) in Leaving)
        {
            try
            {
                Restore(hidden);
            }
            catch (Exception)
            {
                // The display went with the match
            }
        }
        Leaving.Clear();
        foreach (var burst in Bursts)
        {
            if (burst.Look != null) Object.Destroy(burst.Look);
        }
        Bursts.Clear();
    }

    /// <summary>Builds the parts of a look under <paramref name="parent"/>, from its layout and the meshes made for it</summary>
    internal static GameObject Build(Newtonsoft.Json.Linq.JArray layout, Transform parent)
    {
        var made = new List<GameObject>();
        foreach (var token in layout)
        {
            var part = new GameObject((string?) token["name"] ?? "Part");
            var index = (int?) token["parent"] ?? -1;
            part.transform.SetParent(index >= 0 && index < made.Count ? made[index].transform : parent, false);
            var p = token["p"]!;
            var r = token["r"]!;
            var sc = token["s"]!;
            part.transform.localPosition = new Vector3((float) p[0]!, (float) p[1]!, (float) p[2]!);
            part.transform.localRotation = new Quaternion((float) r[0]!, (float) r[1]!, (float) r[2]!, (float) r[3]!);
            part.transform.localScale = new Vector3((float) sc[0]!, (float) sc[1]!, (float) sc[2]!);
            if ((string?) token["mesh"] is {Length: > 0} name)
            {
                var mesh = MeshFor(name, (string?) token["kind"] ?? "box",
                    token["args"] is Newtonsoft.Json.Linq.JArray args ? args.Select(arg => (float) arg).ToArray() : []);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            made.Add(part);
        }

        made[0].name = RootName;
        return made[0];
    }

    internal static Mesh MeshFor(string name, string kind, float[] args)
    {
        if (Meshes.TryGetValue(name, out var mesh) && mesh != null) return mesh;
        mesh = GildebloonMeshes.Make(kind, args);
        mesh.name = name;
        Meshes[name] = mesh;
        return mesh;
    }

    internal static Material MaterialFor(string key, Material? template)
    {
        // One per texture and the shader it is made with: the boss's from its body, the map's pile from the map
        var cacheKey = template != null && template.shader != null ? $"{key}|{template.shader.name}" : key;
        if (Materials.TryGetValue(cacheKey, out var made) && made != null) return made;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var material = template != null ? new Material(template) : new Material(shader);
        material.name = $"Gildebloon {key}";
        material.hideFlags = HideFlags.DontUnloadUnusedAsset;
        if (Textures.TryGetValue(key, out var texture))
        {
            material.mainTexture = texture;
            foreach (var property in new[] {"_BaseMap", "_MainTex", "_BaseTexture"})
            {
                if (material.HasProperty(property)) material.SetTexture(property, texture);
            }
        }

        foreach (var property in new[] {"_BaseColor", "_Color"})
        {
            if (material.HasProperty(property)) material.SetColor(property, Color.white);
        }

        Materials[cacheKey] = material;
        return material;
    }

    private static Transform? Find(GameObject root, string name) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

    /// <summary>Without the model the Bloonarius body is tinted gold</summary>
    private static void Tint(Shown look, List<Renderer> renderers)
    {
        var block = new MaterialPropertyBlock();
        var gold = new Color(1f, 0.78f, 0.2f);
        foreach (var renderer in renderers)
        {
            renderer.GetPropertyBlock(block);
            block.SetColor("_Color", gold);
            block.SetColor("_BaseColor", gold);
            renderer.SetPropertyBlock(block);
        }

        look.Tinted = true;
    }

    private static void Animate(Shown look, Bloon boss)
    {
        if (look.Look == null) return;
        if (look.Body != null)
        {
            AnimateBody(look, look.Body, boss);
            return;
        }

        var time = Time.time;
        var delta = Time.deltaTime;
        if (look.Dial != null) look.Dial.Rotate(0, 120 * delta, 0, Space.Self);
        if (look.Ring != null) look.Ring.Rotate(0, -45 * delta, 0, Space.Self);

        // The bags empty as its health goes
        var health = boss.bloonModel.maxHealth > 0 ? Math.Clamp(boss.health / (float) boss.bloonModel.maxHealth, 0, 1) : 1;
        var bag = look.BagScale * (0.55f + 0.45f * health);
        if (look.BagLeft != null) look.BagLeft.localScale = bag;
        if (look.BagRight != null) look.BagRight.localScale = bag;

        // At a skull the door bursts open and coins spray out
        var skulls = SkullsPassed(boss);
        if (skulls > look.Skulls)
        {
            look.Skulls = skulls;
            look.BurstStart = time;
            Spray(look, 14);
        }

        if (look.Door != null)
        {
            var age = time - look.BurstStart;
            var open = age < 1.2f ? Mathf.Sin(Mathf.Clamp01(age / 1.2f) * Mathf.PI) : 0;
            look.Door.localPosition = look.DoorPosition + Vector3.up * (0.35f * open);
            look.Door.localRotation = Quaternion.Euler(0, 0, -70 * open);
        }

        MoveSpray(look, delta, 1.5f);
    }

    /// <summary>
    /// Whether a gone boss leaked rather than was beaten: it still has health. Read from the bloon itself, not the
    /// last frame's share, since the hit that beats it may come in the same frame it is gone.
    /// </summary>
    private static bool Leaked(Bloon boss)
    {
        try
        {
            return boss.health > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Remembers when acid was last at the boss, looking only now and then and only when a tower throws it</summary>
    private static void LookForAcid(Shown look, Bloon boss, float time)
    {
        if (time >= look.NextTowerLook)
        {
            look.NextTowerLook = time + TowerLookSeconds;
            look.AcidTowers = HasAcidTowers();
        }

        // Seen just now it counts for a while: no need to look again before that is about to end
        if (!look.AcidTowers || time < look.NextAcidLook || time - look.LastAcidNear < AcidSeconds - AcidLookSeconds) return;
        look.NextAcidLook = time + AcidLookSeconds;
        if (AcidNear(boss)) look.LastAcidNear = time;
    }

    /// <summary>Whether a tower that throws acid is in the match</summary>
    private static bool HasAcidTowers()
    {
        foreach (var name in Gildebloon.AcidTowers)
        {
            foreach (var _ in InGame.instance.bridge.Simulation.towerManager.GetTowersByBaseId(name).ToList()) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a projectile of the acid towers (Tarnish) is at the boss now. The game's damage can't be hooked
    /// (patching <c>Bloon.Damage</c> crashes it), so a hit right after one is near counts as theirs.
    /// </summary>
    private static bool AcidNear(Bloon boss)
    {
        try
        {
            var position = boss.Position;
            foreach (var projectile in InGame.instance.GetProjectiles())
            {
                var model = projectile?.projectileModel;
                if (model == null || !IsAcid(model)) continue;
                var dx = projectile!.Position.X - position.X;
                var dy = projectile.Position.Y - position.Y;
                if (dx * dx + dy * dy <= AcidReach * AcidReach) return true;
            }
        }
        catch (Exception)
        {
            // a projectile went in the middle of the look
        }

        return false;
    }

    private static bool IsAcid(Il2CppAssets.Scripts.Models.Towers.Projectiles.ProjectileModel model)
    {
        if (AcidModels.TryGetValue(model.Pointer, out var acid)) return acid;
        acid = model.GetBehaviors<Il2CppAssets.Scripts.Models.Towers.Projectiles.Behaviors.DamageModifierForTagModel>()
            .Any(modifier => modifier.name.EndsWith(Gildebloon.Tarnish));
        AcidModels[model.Pointer] = acid;
        return acid;
    }

    private static float HealthShare(Bloon boss) =>
        boss.bloonModel.maxHealth > 0 ? Math.Clamp(boss.health / (float) boss.bloonModel.maxHealth, 0, 1) : 1;

    /// <summary>
    /// Starts the modelled body's animations from what happened since the last frame, then poses it. A hit right after an
    /// Alchemist's or Glue Gunner's projectile was at it plays Tarnish's (<see cref="AcidNear"/>).
    /// </summary>
    private static void AnimateBody(Shown look, GildebloonBody.Instance body, Bloon boss)
    {
        var player = body.Player;
        var time = Time.time;

        LookForAcid(look, boss, Time.unscaledTime);
        var share = HealthShare(boss);
        player.SetBase(GildebloonClipPlayer.BaseFor(share));
        if (look.Hits.Shows(share, time))
        {
            // an Alchemist's potion or a Glue Gunner's glue at it just now: the hit tarnishes the gold
            if (Time.unscaledTime - look.LastAcidNear < AcidSeconds && player.Play("TarnishHit")) TarnishHits++;
            else player.Play("Hit");
        }

        var skulls = SkullsPassed(boss);
        if (skulls > look.Skulls)
        {
            look.Skulls = skulls;
            player.Play("Repossession");
        }

        if (GildebloonBrain.Dashes > look.Dashes)
        {
            look.Dashes = GildebloonBrain.Dashes;
            player.Play("Skittish");
        }

        var armoured = GildebloonBrain.Armour(boss) > 0;
        if (armoured != look.Armoured)
        {
            if (armoured) player.RaiseShell();
            else player.BreakShell();
            look.Armoured = armoured;
        }

        if (pendingToll > 0)
        {
            var toll = pendingToll;
            pendingToll = 0;
            if (player.Play("Toll") && toll >= SmugToll) player.Queue("IdleSmug");
        }

        // After the Toll, which often comes in the same frame and matters more
        if (pendingInterest > 0)
        {
            pendingInterest = 0;
            player.PlayInterest();
        }

        // Now and then, when nothing else plays, one of its idles
        if (player.Current != null) look.NextIdle = Math.Max(look.NextIdle, time + 6);
        else if (time >= look.NextIdle && player.Base == "Idle")
        {
            player.Play(UnityEngine.Random.value < 0.5f ? "IdleCount" : "IdlePolish");
            look.NextIdle = time + UnityEngine.Random.Range(9f, 15f);
        }

        player.Advance(Time.deltaTime);
        GildebloonBody.Apply(body);
    }

    /// <summary>Throws <paramref name="count"/> coins out of the look's top</summary>
    private static void Spray(Shown look, int count)
    {
        var coin = look.Ring != null && look.Ring.childCount > 0 ? look.Ring.GetChild(0) : null;
        if (look.Look == null) return;
        var template = coin != null ? coin.gameObject : CoinFor(look, look.Look);
        if (template == null) return;
        var parent = look.Coins != null ? look.Coins : look.Look.transform;
        for (var i = 0; i < count; i++)
        {
            var angle = i * Mathf.PI * 2 / count;
            var copy = Object.Instantiate(template, parent, false).transform;
            copy.localPosition = new Vector3(0, 0.9f, 0);
            copy.localScale = coin != null ? coin.localScale : new Vector3(0.16f, 1, 0.16f);
            var speed = 1.8f + (i % 3) * 0.4f;
            look.Spray.Add((copy, new Vector3(Mathf.Cos(angle) * speed, 2.5f, Mathf.Sin(angle) * speed)));
        }
    }

    /// <summary>A coin for a look without a ring of coins (a Tax Collector's)</summary>
    private static GameObject? CoinFor(Shown look, GameObject root)
    {
        Material? material;
        if (look.ModelledCollector)
        {
            // Its material has the body's colours, not a coin's; the coins at the seized towers have the right one
            material = GildebloonSeizeLook.Material("Gold");
            if (material == null) return null;
            if (look.Coins == null)
            {
                // The sizes and speeds of the coins are for the older look, which is longer in its own units
                look.Coins = new GameObject(CoinsName).transform;
                look.Coins.SetParent(root.transform, false);
                look.Coins.localScale = Vector3.one * (GildebloonBody.CollectorModelLength / CollectorModelLength);
            }
        }
        else
        {
            var hull = Find(root, "Hull");
            var renderer = hull != null ? hull.GetComponent<MeshRenderer>() : null;
            if (renderer == null) return null;
            material = renderer.sharedMaterial;
        }

        var coin = new GameObject("Coin");
        coin.transform.SetParent(look.Coins != null ? look.Coins : root.transform, false);
        coin.AddComponent<MeshFilter>().sharedMesh = MeshFor("Gold_Coin", "cylinder", [16, 1, 0.15f]);
        coin.AddComponent<MeshRenderer>().sharedMaterial = material;
        coin.SetActive(false);
        return coin;
    }

    /// <summary>Moves the sprayed coins, and takes them away <paramref name="seconds"/> after the spray</summary>
    private static void MoveSpray(Shown look, float delta, float seconds)
    {
        var time = Time.time;
        for (var i = look.Spray.Count - 1; i >= 0; i--)
        {
            var (coin, velocity) = look.Spray[i];
            if (coin == null || time - look.BurstStart > seconds)
            {
                if (coin != null) Object.Destroy(coin.gameObject);
                look.Spray.RemoveAt(i);
                continue;
            }

            if (!coin.gameObject.activeSelf) coin.gameObject.SetActive(true);
            velocity += Vector3.down * (4 * delta);
            look.Spray[i] = (coin, velocity);
            coin.localPosition += velocity * delta;
            coin.Rotate(400 * delta, 0, 0, Space.Self);
        }
    }

    private static int SkullsPassed(Bloon boss)
    {
        var skulls = ModCustomBoss.SkullsOf(boss.bloonModel);
        if (skulls == null || boss.bloonModel.maxHealth <= 0) return 0;
        var share = boss.health / (double) boss.bloonModel.maxHealth;
        return skulls.Count(skull => share <= skull);
    }

    // ---------- Loading ----------

    /// <summary>
    /// Reads the layout and the textures. Nothing comes from a bundle: loading a prefab, mesh or texture from one
    /// crashes the game (57.4), so the meshes are made here (<see cref="GildebloonMeshes"/>) and the textures are
    /// pictures of the mod like its icon. Done at the main menu.
    /// </summary>
    public static void Load()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            ReadLayouts();
            GildebloonPileMesh.Load();
            GildebloonBody.Load();
            GildebloonMapOoze.Load();
            GildebloonPadlock.Load();
            if (!listening)
            {
                listening = true;
                GildebloonBrain.CashTaken += cash =>
                {
                    if (cash > 0) pendingToll += cash;
                    else payoutAt = Time.time;
                };
                GildebloonBrain.InterestAdded += _ => pendingInterest++;
            }
            foreach (var name in TextureNames)
            {
                var texture = BTD_Mod_Helper.Api.ModContent.GetTexture<ModMain>($"Gildebloon{name}Texture");
                if (texture == null) continue;
                texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
                Textures[name] = texture;
            }

            if (!Layouts.ContainsKey("Gildebloon")) Problem = $"{LayoutResource} is missing";
            else if (Textures.Count < TextureNames.Length) Problem = "Gildebloon's textures are missing";
        }
        catch (Exception e)
        {
            Problem = $"Gildebloon's look could not be loaded: {e.Message}";
        }

        if (Problem != null) ModHelper.Warning<ModMain>($"{Problem}; Gildebloon is a gold Bloonarius instead");
        else ModHelper.Msg<ModMain>("Gildebloon's look loaded");
    }

    private static void ReadLayouts()
    {
        using var stream = typeof(GildebloonLook).Assembly.GetManifestResourceStream(LayoutResource);
        if (stream == null) return;
        using var reader = new StreamReader(stream);
        var json = Newtonsoft.Json.Linq.JObject.Parse(reader.ReadToEnd());
        foreach (var (name, value) in json)
        {
            if (value is Newtonsoft.Json.Linq.JArray parts && parts.Count > 0) Layouts[name] = parts;
        }
    }
}
