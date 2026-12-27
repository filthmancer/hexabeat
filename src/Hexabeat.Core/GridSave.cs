using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Hexabeat.Core;

/// <summary>
/// What is on the grid as text, to keep between visits: JSON, packed by <see cref="CompactJson"/>. The signals crossing
/// it are not kept.
/// </summary>
public static class GridSave
{
    // Kinds, directions and sounds go by name, so adding or reordering them leaves old saves good.
    // A save leaves out whatever is at its default here. So once a default here is in use it must stay as it is, even if what
    // new tiles start with changes: that is why these are plain numbers and not the tiles' own constants.
    /// <param name="BeatUnit">The note that sound lengths, rests and decays count in. Older saves have none, as it was a setting outside the grid.</param>
    private sealed record Grid(List<Engine?>? Engines = null, List<Note?>? Sounds = null, List<Effect?>? Effects = null, List<Switched?>? Cells = null, int? BeatUnit = null);
    /// <summary>A cell that is not as it is on a new grid.</summary>
    private sealed record Switched(int Q = 0, int R = 0, bool Enabled = false);
    /// <param name="BeatUnit">None if it is the same as the grid's.</param>
    private sealed record Engine(int Q = 0, int R = 0, string? Kind = null, List<Facing?>? Ways = null, int Every = 8, int Offset = 0, int Life = 16, bool Sequential = false, int Rest = 0,
        int Fill = 25, int Decay = 2, bool StaysFull = false, List<Cell?>? Links = null, int? BeatUnit = null, int HoldMin = 4, int HoldMax = 4);
    private sealed record Facing(string? Dir = null, int Weight = 1);
    /// <param name="Length">Only in older saves, which have no <paramref name="Beats"/>: the length in sixteenth notes.</param>
    private sealed record Note(int Q = 0, int R = 0, string? Sound = null, int Pitch = 0, int? Beats = null, string? Wave = "Sine", string? Drum = "Bass", int? Length = null);
    private sealed record Effect(int Q = 0, int R = 0, string? Kind = null, EnvelopeSave? Envelope = null, FilterSave? Filter = null, List<Cell?>? Links = null, List<Cell?>? Sweeps = null);
    private sealed record EnvelopeSave(int Attack = 2, int Decay = 12, int Sustain = 10, int Release = 14, int Empty = 4);
    private sealed record FilterSave(string? Type = "LowPass", int Cutoff = 54, int Resonance = 3, int Sweep = 6, int Full = 78);
    private sealed record Cell(int Q = 0, int R = 0);

    private static readonly JsonSerializerOptions LeaveOutDefaults = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                type =>
                {
                    if (type.Kind != JsonTypeInfoKind.Object) return;
                    var defaults = type.Type.GetConstructors().SelectMany(c => c.GetParameters()).Where(p => p.HasDefaultValue).ToDictionary(p => p.Name!, p => p.DefaultValue);
                    foreach (var property in type.Properties)
                    {
                        if (defaults.TryGetValue(property.Name, out var unset)) property.ShouldSerialize = (_, value) => !Equals(value, unset);
                    }
                },
            },
        },
    };

    /// <summary>What the tone was called when a sine was all it could be.</summary>
    private const string OldToneId = "sine";

    public static string Write(World world) => CompactJson.Write(ToJson(world));

    /// <summary>The grid as a file to take away: the same as <see cref="Write"/>, but under Grid, with the tempo it is played at.</summary>
    public static string Export(World world, int bpm) => CompactJson.Write(new JsonObject { ["Bpm"] = bpm, ["Grid"] = ToJson(world) });

    private static JsonNode? ToJson(World world) => JsonSerializer.SerializeToNode(new Grid(
        List(world.Engines, e => new Engine(e.Key.Q, e.Key.R, e.Value.Kind.ToString(),
            List(e.Value.Ways, w => new Facing(w.Dir.ToString(), w.Weight)), e.Value.Every, e.Value.Offset, e.Value.Life, e.Value.Sequential, e.Value.Rest,
            e.Value.Fill, e.Value.Decay, e.Value.StaysFull, Cells(world.Pours.Where(p => p.Cup == e.Key).Select(p => p.Target)),
            e.Value.BeatUnit == World.BeatUnit ? null : e.Value.BeatUnit, e.Value.HoldMin, e.Value.HoldMax)),
        List(world.Sounds, s => new Note(s.Key.Q, s.Key.R, s.Value.Sound.Id, s.Value.Pitch, s.Value.Length, s.Value.Wave.ToString(), s.Value.Drum.ToString())),
        List(world.Effects, e => new Effect(e.Key.Q, e.Key.R, e.Value.Kind.ToString(),
            new(e.Value.Envelope.Attack, e.Value.Envelope.Decay, e.Value.Envelope.Sustain, e.Value.Envelope.Release, e.Value.Envelope.Empty),
            new(e.Value.Filter.Type.ToString(), e.Value.Filter.Cutoff, e.Value.Filter.Resonance, e.Value.Filter.Sweep, e.Value.Filter.Full),
            Cells(world.Links.Where(l => l.Effect == e.Key).Select(l => l.Sound)), Cells(world.SweptBy(e.Key)))),
        List(world.Cells.Where(c => world.IsEnabled(c) != world.StartsEnabled(c)), c => new Switched(c.Q, c.R, world.IsEnabled(c))), World.BeatUnit), LeaveOutDefaults);

    /// <summary>Null if there are none, so it is left out.</summary>
    private static List<TSave?>? List<T, TSave>(IEnumerable<T> items, Func<T, TSave> save) where TSave : class =>
        items.Select(i => (TSave?)save(i)).ToList() is { Count: > 0 } list ? list : null;

    private static List<Cell?>? Cells(IEnumerable<Hex> cells) => List(cells, c => new Cell(c.Q, c.R));

    /// <summary>
    /// Puts saved items on the grid. Settings out of range are brought within it, and items this version does not know
    /// are left out. Text that is not a save at all changes nothing. Saves from before they were packed, in ordinary JSON, are read too.
    /// </summary>
    /// <param name="beatUnit">The note every beat was when an older save was made, 8 for an eighth. Emitters take it on as their own, and other times in it are converted.</param>
    public static void Read(World world, string save, int beatUnit = World.BeatUnit)
    {
        Grid? grid;
        try { grid = CompactJson.Read(save).Deserialize<Grid>(); }
        catch (JsonException) { return; }

        int unit = grid?.BeatUnit is > 0 and var u ? u : beatUnit;

        foreach (var c in grid?.Cells ?? new())
        {
            if (c is not null) world.SetEnabled(new(c.Q, c.R), c.Enabled);
        }
        foreach (var e in grid?.Engines ?? new())
        {
            if (e is null || !Known(e.Kind, out EngineKind kind)) continue;
            var ways = new List<Way>();
            foreach (var w in e.Ways ?? new())
            {
                if (w is not null && Known(w.Dir, out HexDir dir) && ways.All(x => x.Dir != dir)) ways.Add(new(dir, Math.Clamp(w.Weight, 1, Way.MaxWeight)));
            }
            if (ways.Count == 0) continue;
            int holdMax = Math.Clamp(e.HoldMax, 0, EngineTile.MaxHold);
            int every = Math.Clamp(e.Every, 1, EngineTile.MaxEvery);
            world.SetEngine(new(e.Q, e.R), new EngineTile(kind, kind == EngineKind.Arrow ? ways.ToArray() : new[] { ways[0] },
                every, Math.Clamp(e.Offset, 0, every - 1), Math.Clamp(e.Life, 1, EngineTile.MaxLife), kind == EngineKind.Arrow && e.Sequential,
                Math.Clamp(InBeats(e.Rest, unit), 0, EngineTile.MaxRest),
                Math.Clamp(e.Fill, 1, EngineTile.FullCup), Math.Clamp(Rounded(e.Decay * unit / (double)World.BeatUnit), 0, EngineTile.FullCup), e.StaysFull,
                Array.Find(EngineTile.BeatUnits, b => b == (e.BeatUnit ?? unit)) is > 0 and var own ? own : World.BeatUnit,
                Math.Clamp(e.HoldMin, 0, holdMax), holdMax));
        }
        foreach (var s in grid?.Sounds ?? new())
        {
            if (s is null || Sound.All.FirstOrDefault(x => x.Id == (s.Sound == OldToneId ? Sound.Tone.Id : s.Sound)) is not { } sound) continue;
            world.SetSound(new(s.Q, s.R), new SoundTile(sound,
                Math.Clamp(s.Pitch, SoundTile.MinPitch, SoundTile.MaxPitch), Math.Clamp(s.Beats is { } beats ? InBeats(beats, unit) : s.Length is { } sixteenths ? InBeats(sixteenths, 16) : SoundTile.DefaultLength, 1, SoundTile.MaxLength),
                Known(s.Wave, out Wave wave) ? wave : Wave.Sine, Known(s.Drum, out Drum drum) ? drum : Drum.Bass));
        }
        // After the sounds, which they link to.
        foreach (var e in grid?.Effects ?? new())
        {
            if (e is null || !Known(e.Kind, out EffectKind kind)) continue;
            var tile = new EffectTile { Kind = kind };
            if (e.Envelope is { } v)
            {
                tile = tile with
                {
                    Envelope = new(Math.Clamp(v.Attack, 0, Envelope.MaxTime), Math.Clamp(v.Decay, 0, Envelope.MaxTime),
                        Math.Clamp(v.Sustain, 0, Envelope.MaxSustain), Math.Clamp(v.Release, 0, Envelope.MaxTime), Math.Clamp(v.Empty, 0, Envelope.MaxSustain)),
                };
            }
            if (e.Filter is { } f && Known(f.Type, out FilterType type))
            {
                tile = tile with { Filter = new(type, Math.Clamp(f.Cutoff, 0, Filter.MaxCutoff), Math.Clamp(f.Resonance, 0, Filter.MaxResonance),
                    Math.Clamp(f.Sweep, -Filter.MaxSweep, Filter.MaxSweep), Math.Clamp(f.Full, 0, Filter.MaxCutoff)) };
            }
            var at = new Hex(e.Q, e.R);
            world.SetEffect(at, tile);
            foreach (var link in e.Links ?? new())
            {
                if (link is not null) world.SetLinked(at, new(link.Q, link.R), true);
            }
        }
        // Once everything is there to link to.
        foreach (var e in grid?.Engines ?? new())
        {
            foreach (var target in e?.Links ?? new())
            {
                if (target is not null) world.SetPouring(new(e!.Q, e.R), new(target.Q, target.R), true);
            }
        }
        foreach (var e in grid?.Effects ?? new())
        {
            foreach (var filter in e?.Sweeps ?? new())
            {
                if (filter is not null) world.SetSweeping(new(e!.Q, e.R), new(filter.Q, filter.R), true);
            }
        }
    }

    /// <summary>A time in some note as beats, to the nearest whole one.</summary>
    private static int InBeats(int time, int unit) => Rounded(time * (double)World.BeatUnit / unit);

    /// <summary>Up from halfway.</summary>
    private static int Rounded(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    /// <summary>TryParse alone also takes numbers, whatever they are.</summary>
    private static bool Known<T>(string? name, out T value) where T : struct, Enum => Enum.TryParse(name, out value) && Enum.IsDefined(value);
}
