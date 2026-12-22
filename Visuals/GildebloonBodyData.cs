using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;

namespace GildebloonMod;

/// <summary>
/// Gildebloon's body and animations as modelled in Blender (#25, tools/blender/gildebloon-boss.py), read from
/// Bundles/gildebloon-body.gba.gz (tools/blender/export-boss.py, which describes the format). Free of the game's types,
/// so the unit tests read it too; <see cref="GildebloonBody"/> makes the game's meshes from it.
/// </summary>
public sealed class GildebloonBodyData
{
    public const string Magic = "GBA2";

    /// <summary>A part's position, rotation and scale, in its parent's space (Unity's axes)</summary>
    public readonly record struct Pose(Vector3 Position, Quaternion Rotation, Vector3 Scale)
    {
        public static Pose Lerp(Pose a, Pose b, float t) =>
            new(Vector3.Lerp(a.Position, b.Position, t), Quaternion.Slerp(a.Rotation, b.Rotation, t),
                Vector3.Lerp(a.Scale, b.Scale, t));
    }

    /// <summary>
    /// A ramp row: its kind (0 toon; see-through: 1 fading out along the ramp, a shadow; 2 showing most at its end, the
    /// Vault's rim; 3 fading out from its start, the glow round the map), shade, base and light colours (RGB bytes),
    /// where base and light start, how opaque
    /// </summary>
    public sealed record Row(byte Kind, byte[] Shade, byte[] Base, byte[] Light, float Cut, float LightCut, float Alpha)
    {
        public bool SeeThrough => Kind != 0;

        /// <summary>How opaque the ramp is at <paramref name="x"/> (0 to 1 along it)</summary>
        public float AlphaAt(float x) => Kind switch
        {
            1 => Alpha * (1 - SmoothStep(0.5f, 1, x)),
            2 => Alpha * (0.2f + 0.8f * x * x),
            3 => Alpha * (1 - SmoothStep(0, 1, x)),
            _ => Alpha
        };

        private static float SmoothStep(float from, float to, float x)
        {
            var t = Math.Clamp((x - from) / (to - from), 0, 1);
            return t * t * (3 - 2 * t);
        }
    }

    public sealed class Part
    {
        public string Name = "";
        public int Parent;
        public bool Elite, SeeThrough;
        public Pose Rest;
        public int VertexCount, IndexCount;

        /// <summary>The mesh as the file has it, little-endian floats and ints, to copy into the game's arrays at once</summary>
        public byte[] Positions = [], Uvs = [], Indices = [];

        /// <summary>How lit each corner is for each way to face (<see cref="LightSteps"/> bytes per corner, 0-255)</summary>
        public byte[] Lights = [];

        /// <summary>
        /// The UVs for facing <paramref name="step"/>: x from <see cref="Lights"/>, y (the ramp row) as in
        /// <see cref="Uvs"/>; as bytes, little-endian floats, to copy into the game's array at once
        /// </summary>
        public byte[] UvsFor(int step, int steps)
        {
            var bytes = (byte[]) Uvs.Clone();
            for (var v = 0; v < VertexCount; v++)
            {
                var x = (Lights[v * steps + step] + 0.5f) / 256f;
                BitConverter.TryWriteBytes(bytes.AsSpan(v * 8, 4), x);
            }

            return bytes;
        }
    }

    public sealed class Clip
    {
        public string Name = "";
        public int Frames;
        public float Fps = 24;
        public bool Loops;

        /// <summary>Per part that moves in it, its pose on each frame</summary>
        public readonly Dictionary<int, Pose[]> Tracks = new();

        public float Seconds => Frames / Fps;

        /// <summary>The part's pose <paramref name="seconds"/> in, between frames; null when it doesn't move in this clip</summary>
        public Pose? Sample(int part, float seconds)
        {
            if (!Tracks.TryGetValue(part, out var frames) || frames.Length == 0) return null;
            var at = seconds * Fps;
            if (Loops) at %= frames.Length;
            at = Math.Clamp(at, 0, frames.Length - 1);
            var i = (int) MathF.Floor(at);
            var next = Loops ? (i + 1) % frames.Length : Math.Min(i + 1, frames.Length - 1);
            return Pose.Lerp(frames[i], frames[next], at - i);
        }
    }

    /// <summary>How many ways to face the toon bands are baked for, evenly round, anticlockwise seen from above from
    /// facing the camera</summary>
    public int LightSteps { get; private set; } = 1;

    public List<Row> Rows { get; } = [];
    public List<Part> Parts { get; } = [];
    public Dictionary<string, Clip> Clips { get; } = new();

    public int PartIndex(string name) => Parts.FindIndex(part => part.Name == name);

    /// <summary>
    /// The light step for a body turned <paramref name="clockwiseDegrees"/> (seen from above, as the game's yaw turns)
    /// away from facing the camera: the baked steps turn the other way round, anticlockwise
    /// </summary>
    public int LightStepFor(float clockwiseDegrees)
    {
        var step = (int) MathF.Round(-clockwiseDegrees / (360f / LightSteps));
        return (step % LightSteps + LightSteps) % LightSteps;
    }

    /// <summary>Reads a gzipped GBA1 file</summary>
    public static GildebloonBodyData Read(Stream gzipped)
    {
        // Unpacked whole first: read straight from the gzip stream, four bytes at a time, it took 6 s in the game
        using var memory = new MemoryStream();
        using (var gzip = new GZipStream(gzipped, CompressionMode.Decompress)) gzip.CopyTo(memory);
        memory.Position = 0;
        using var reader = new BinaryReader(memory);
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != Magic) throw new InvalidDataException($"not a {Magic} body");
        var data = new GildebloonBodyData {LightSteps = Math.Max(1, (int) reader.ReadByte())};

        var rows = reader.ReadInt32();
        for (var i = 0; i < rows; i++)
        {
            var kind = reader.ReadByte();
            var shade = reader.ReadBytes(3);
            var @base = reader.ReadBytes(3);
            var light = reader.ReadBytes(3);
            data.Rows.Add(new Row(kind, shade, @base, light, reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
        }

        var parts = reader.ReadInt32();
        for (var i = 0; i < parts; i++)
        {
            var part = new Part {Name = ReadName(reader), Parent = reader.ReadInt32()};
            var flags = reader.ReadByte();
            part.Elite = (flags & 1) != 0;
            part.SeeThrough = (flags & 2) != 0;
            part.Rest = ReadPose(reader);
            if (part.Parent >= i) throw new InvalidDataException($"{part.Name}'s parent comes after it");
            part.VertexCount = reader.ReadInt32();
            if (part.VertexCount > 0)
            {
                part.Positions = ReadExactly(reader, part.VertexCount * 12);
                part.Uvs = ReadExactly(reader, part.VertexCount * 8);
                part.Lights = ReadExactly(reader, part.VertexCount * data.LightSteps);
                part.IndexCount = reader.ReadInt32();
                part.Indices = ReadExactly(reader, part.IndexCount * 4);
            }

            data.Parts.Add(part);
        }

        var clips = reader.ReadInt32();
        for (var i = 0; i < clips; i++)
        {
            var clip = new Clip {Name = ReadName(reader), Frames = reader.ReadInt32(), Fps = reader.ReadSingle(), Loops = reader.ReadByte() != 0};
            var tracks = reader.ReadInt32();
            for (var t = 0; t < tracks; t++)
            {
                var part = reader.ReadInt32();
                if (part < 0 || part >= data.Parts.Count) throw new InvalidDataException($"{clip.Name} moves a part that isn't there");
                var frames = new Pose[clip.Frames];
                for (var f = 0; f < clip.Frames; f++) frames[f] = ReadPose(reader);
                clip.Tracks[part] = frames;
            }

            data.Clips[clip.Name] = clip;
        }

        return data;
    }

    private static string ReadName(BinaryReader reader) => Encoding.UTF8.GetString(ReadExactly(reader, reader.ReadByte()));

    private static Pose ReadPose(BinaryReader reader)
    {
        var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        var rotation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        var scale = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        return new Pose(position, rotation, scale);
    }

    private static byte[] ReadExactly(BinaryReader reader, int count)
    {
        var bytes = reader.ReadBytes(count);
        if (bytes.Length != count) throw new EndOfStreamException($"{count} bytes expected, {bytes.Length} there");
        return bytes;
    }
}

/// <summary>
/// Plays Gildebloon's animations (#25): a base loop (Idle, or a damage state's), one animation at a time over it, a
/// short blend between them. A new animation only cuts in over one that matters as much or less (<see cref="Priority"/>);
/// <see cref="Final"/> ones hold their last frame. Free of the game's types: the look asks it for each part's pose.
/// </summary>
public sealed class GildebloonClipPlayer
{
    /// <summary>What may cut in over what: higher wins; equal cuts in too</summary>
    public static readonly IReadOnlyDictionary<string, int> Priority = new Dictionary<string, int>
    {
        ["Death"] = 100, ["Escape"] = 100, ["Payout"] = 100,
        ["Spawn"] = 90, ["EliteSpawn"] = 90,
        ["Repossession"] = 80,
        ["VaultBreak"] = 70,
        ["Dispatch"] = 60,
        ["Skittish"] = 50,
        ["Toll"] = 40, ["Interest"] = 40, ["VaultUp"] = 40,
        ["TarnishHit"] = 30,
        ["Hit"] = 20,
        ["IdleCount"] = 10, ["IdlePolish"] = 10, ["IdleSmug"] = 10
    };

    /// <summary>Animations that end it: they hold their last frame instead of going back to the base loop</summary>
    public static readonly IReadOnlyCollection<string> Final = ["Death", "Escape", "Payout"];

    public const float BlendSeconds = 0.12f;

    /// <summary>
    /// The least time between two Interest animations. The Vault earns it every second, more often than the animation is
    /// long (#49); every 4 it comes once between two Tolls, which are 6 apart, and is over before the next
    /// </summary>
    public const float InterestSeconds = 4;

    /// <summary>The loop under the animations at a share of health: Idle, then the three damage states</summary>
    public static string BaseFor(float share) =>
        share <= 0.10f ? "Damaged10" : share <= 0.33f ? "Damaged33" : share <= 0.66f ? "Damaged66" : "Idle";

    private readonly GildebloonBodyData data;
    private GildebloonBodyData.Clip? baseClip, clip, from;
    private float baseTime, time, fromTime, blend = BlendSeconds, sinceInterest = InterestSeconds;

    /// <summary>What waits for the animation playing, in the order it came</summary>
    private readonly List<string> queued = [];

    /// <summary>
    /// The part that is the shield (-1 without one, as the padlock's), how it is while the shield is up, whether it is
    /// up now and whether it was in the pose blended from. Only VaultUp, VaultBreak and Interest move it: the loops and
    /// the rest have it at no size, so it is held here (#40)
    /// </summary>
    private readonly int shellPart = -1;
    private readonly GildebloonBodyData.Pose shellUp;
    private bool shell, fromShell;

    /// <summary>
    /// How far into VaultBreak its shell is whole. It builds the shell first, for one that wasn't there; before this a
    /// shell that is up stays whole
    /// </summary>
    private const float ShellWholeSeconds = 13 / 24f;

    public GildebloonClipPlayer(GildebloonBodyData data, string baseClip = "Idle")
    {
        this.data = data;
        var part = data.PartIndex("VaultShell");
        if (part >= 0 && data.Clips.TryGetValue("VaultUp", out var up) && up.Tracks.TryGetValue(part, out var track) && track.Length > 0)
        {
            shellPart = part;
            shellUp = track[^1];
        }
        SetBase(baseClip);
    }

    /// <summary>The animation playing over the base loop, or null</summary>
    public string? Current => clip?.Name;

    public string? Base => baseClip?.Name;

    /// <summary>The last animation started, for tests</summary>
    public string? LastPlayed { get; private set; }

    /// <summary>Whether an animation that ends it has played to its last frame</summary>
    public bool Finished => clip != null && Final.Contains(clip.Name) && time >= clip.Seconds;

    /// <summary>Changes the loop under the animations (a damage state's); the time carries on so it doesn't jump</summary>
    public void SetBase(string name)
    {
        if (baseClip?.Name == name || !data.Clips.TryGetValue(name, out var next)) return;
        if (clip == null) StartBlend(baseClip, baseTime);
        baseClip = next;
    }

    /// <summary>Starts an animation if it is there and may cut in over the one playing; false if it may not</summary>
    public bool Play(string name)
    {
        if (!data.Clips.TryGetValue(name, out var next)) return false;
        if (clip != null && Rank(name) < Rank(clip.Name)) return false;
        if (clip != null && Final.Contains(clip.Name) && !Final.Contains(name)) return false;
        // An idle that waited was for the one cut off: no smug look as the shield shatters in the middle of a Toll
        queued.RemoveAll(waiting => Rank(waiting) <= Rank("IdleSmug"));
        Begin(next);
        return true;
    }

    private void Begin(GildebloonBodyData.Clip next)
    {
        StartBlend(clip ?? baseClip, clip != null ? time : baseTime);
        clip = next;
        time = 0;
        // What waited for the animation before it doesn't come after its end (#37); a Payout is queued after Death starts
        if (Final.Contains(next.Name)) queued.Clear();
        shell = next.Name == "VaultUp" || (shell && !Final.Contains(next.Name));
        LastPlayed = next.Name;
    }

    /// <summary>Plays Interest when nothing else plays, and not again at once: it never cuts anything off (#49)</summary>
    public bool PlayInterest()
    {
        if (clip != null || sinceInterest < InterestSeconds || !Play("Interest")) return false;
        sinceInterest = 0;
        return true;
    }

    /// <summary>Plays an animation once the one playing now is done (Payout after Death)</summary>
    public void Queue(string name)
    {
        if (clip == null || (Finished && clip.Name != name)) Play(name);
        else if (!queued.Contains(name)) queued.Add(name);
    }

    /// <summary>
    /// The shield came: VaultUp once what plays now is done (it comes at a skull, with Repossession), and from then on
    /// the shell stays round it until <see cref="BreakShell"/>
    /// </summary>
    public void RaiseShell()
    {
        // The last one still waits to break, so the shell is there
        if (queued.Remove("VaultBreak") && shell) return;
        Queue("VaultUp");
    }

    /// <summary>The shield was there already as this look came (a retry, a continued game): the shell without VaultUp</summary>
    public void HoldShell() => shell = fromShell = shellPart >= 0;

    /// <summary>The shield is gone: VaultBreak, at once if it may cut in</summary>
    public void BreakShell()
    {
        queued.Remove("VaultUp");
        if (!Play("VaultBreak") && (clip == null || !Final.Contains(clip.Name))) Queue("VaultBreak");
    }

    /// <summary>How big the shell of the shield is now, 0 when it isn't there, for tests</summary>
    public float ShellScale => shellPart < 0 ? 0 : PoseOf(shellPart).Scale.X;

    public void Advance(float seconds)
    {
        if (seconds <= 0) return;
        baseTime += seconds;
        blend += seconds;
        fromTime += seconds;
        sinceInterest += seconds;
        if (clip == null) return;
        time += seconds;
        if (time < clip.Seconds) return;
        if (queued.Count > 0)
        {
            // The one playing is done, so the one that waited follows on from it also when it matters less (#49)
            var name = queued[0];
            queued.RemoveAt(0);
            if (data.Clips.TryGetValue(name, out var next))
            {
                Begin(next);
                return;
            }
        }

        if (Final.Contains(clip.Name))
        {
            time = clip.Seconds;
            return;
        }

        StartBlend(clip, clip.Seconds);
        clip = null;
    }

    /// <summary>The pose of a part now</summary>
    public GildebloonBodyData.Pose PoseOf(int part)
    {
        var now = PoseAt(clip, time, part, shell);
        if (blend >= BlendSeconds) return now;
        return GildebloonBodyData.Pose.Lerp(PoseAt(from, fromTime, part, fromShell), now, blend / BlendSeconds);
    }

    private GildebloonBodyData.Pose PoseAt(GildebloonBodyData.Clip? c, float t, int part, bool held)
    {
        var pose = PoseIn(c, t, part) ?? PoseIn(baseClip, baseTime, part) ?? data.Parts[part].Rest;
        if (part != shellPart || !held || c?.Name == "VaultUp") return pose;
        var breaks = c?.Name == "VaultBreak";
        if (breaks && t >= ShellWholeSeconds) return pose;
        // Never smaller than whole; Interest makes it pulse a little bigger
        return (breaks ? pose : shellUp) with {Scale = Vector3.Max(pose.Scale, shellUp.Scale)};
    }

    /// <summary>Whether a part has a pose of its own in the animation playing, for Elite's parts</summary>
    public bool Moves(int part) => clip?.Tracks.ContainsKey(part) == true || (clip == null && baseClip?.Tracks.ContainsKey(part) == true);

    private static GildebloonBodyData.Pose? PoseIn(GildebloonBodyData.Clip? c, float t, int part) =>
        c == null ? null : c.Sample(part, c.Loops ? t : Math.Min(t, c.Seconds));

    private static int Rank(string name) => Priority.TryGetValue(name, out var rank) ? rank : 0;

    private void StartBlend(GildebloonBodyData.Clip? source, float sourceTime)
    {
        from = source;
        fromTime = sourceTime;
        fromShell = shell;
        blend = 0;
        // It has shattered
        if (source?.Name == "VaultBreak") shell = false;
    }
}

/// <summary>
/// When a drop in health shows as a hit: once it has lost <see cref="Share"/> since the last hit shown, over however
/// many frames (#43: a tier 5 seldom loses that much in one), and at most every <see cref="Seconds"/>
/// </summary>
public sealed class GildebloonHits
{
    public const float Share = 0.002f, Seconds = 0.4f;

    private float share = 1, last = -100;

    /// <summary>The share of its health it has when its look comes, which is no hit</summary>
    public void Start(float now) => share = now;

    /// <summary>Whether a hit shows now, with this share of its health left at this time</summary>
    public bool Shows(float now, float time)
    {
        if (now > share) share = now;
        if (now >= share - Share || time - last <= Seconds) return false;
        share = now;
        last = time;
        return true;
    }
}
