using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Hexabeat.Core;

/// <summary>What is on the grid as JSON, to keep between visits. The signals crossing it are not kept.</summary>
public static class GridSave
{
    // Kinds, directions and sounds go by name, so adding or reordering them leaves old saves good.
    /// <param name="BeatUnit">The note that sound lengths, rests and decays count in. Older saves have none, as it was a setting outside the grid.</param>
    private sealed record Grid(List<Engine?>? Engines, List<Note?>? Sounds, List<Effect?>? Effects = null, List<Switched?>? Cells = null, int? BeatUnit = null);
    /// <summary>A cell that is not as it is on a new grid.</summary>
    private sealed record Switched(int Q, int R, bool Enabled);
    private sealed record Engine(int Q, int R, string? Kind, List<Facing?>? Ways, int Every = EngineTile.DefaultEvery, int Offset = 0, int Life = EngineTile.DefaultLife, bool Sequential = false, int Rest = 0,
        int Fill = EngineTile.DefaultFill, int Decay = EngineTile.DefaultDecay, bool StaysFull = false, List<Cell?>? Links = null, int? BeatUnit = null,
        int HoldMin = EngineTile.DefaultHold, int HoldMax = EngineTile.DefaultHold);
    private sealed record Facing(string? Dir, int Weight = 1);
    /// <param name="Length">Only in older saves, which have no <paramref name="Beats"/>: the length in sixteenth notes.</param>
    private sealed record Note(int Q, int R, string? Sound, int Pitch = 0, int? Beats = null, string? Wave = null, string? Drum = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Length = null);
    private sealed record Effect(int Q, int R, string? Kind, Envelope? Envelope, FilterSave? Filter, List<Cell?>? Links, List<Cell?>? Sweeps = null);
    private sealed record FilterSave(string? Type, int Cutoff, int Resonance, int Sweep = Filter.DefaultSweep, int Full = Filter.DefaultFull);
    private sealed record Cell(int Q, int R);

    /// <summary>What the tone was called when a sine was all it could be.</summary>
    private const string OldToneId = "sine";

    public static string Write(World world) => JsonSerializer.Serialize(new Grid(
        world.Engines.Select(e => (Engine?)new Engine(e.Key.Q, e.Key.R, e.Value.Kind.ToString(),
            e.Value.Ways.Select(w => (Facing?)new Facing(w.Dir.ToString(), w.Weight)).ToList(), e.Value.Every, e.Value.Offset, e.Value.Life, e.Value.Sequential, e.Value.Rest,
            e.Value.Fill, e.Value.Decay, e.Value.StaysFull, world.Pours.Where(p => p.Cup == e.Key).Select(p => (Cell?)new Cell(p.Target.Q, p.Target.R)).ToList(), e.Value.BeatUnit,
            e.Value.HoldMin, e.Value.HoldMax)).ToList(),
        world.Sounds.Select(s => (Note?)new Note(s.Key.Q, s.Key.R, s.Value.Sound.Id, s.Value.Pitch, s.Value.Length, s.Value.Wave.ToString(), s.Value.Drum.ToString())).ToList(),
        world.Effects.Select(e => (Effect?)new Effect(e.Key.Q, e.Key.R, e.Value.Kind.ToString(), e.Value.Envelope,
            new(e.Value.Filter.Type.ToString(), e.Value.Filter.Cutoff, e.Value.Filter.Resonance, e.Value.Filter.Sweep, e.Value.Filter.Full),
            world.Links.Where(l => l.Effect == e.Key).Select(l => (Cell?)new Cell(l.Sound.Q, l.Sound.R)).ToList(),
            world.SweptBy(e.Key).Select(f => (Cell?)new Cell(f.Q, f.R)).ToList())).ToList(),
        world.Cells.Where(c => world.IsEnabled(c) != world.StartsEnabled(c)).Select(c => (Switched?)new Switched(c.Q, c.R, world.IsEnabled(c))).ToList(), World.BeatUnit));

    /// <summary>
    /// The grid as a file to take away: what <see cref="Write"/> gives, under Grid, with the tempo it is played at,
    /// laid out to be read.
    /// </summary>
    public static string Export(World world, int bpm) =>
        new JsonObject { ["Bpm"] = bpm, ["Grid"] = JsonNode.Parse(Write(world)) }
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    /// <summary>
    /// Puts saved items on the grid. Settings out of range are brought within it, and items this version does not know
    /// are left out. Text that is not a save at all changes nothing.
    /// </summary>
    /// <param name="beatUnit">The note every beat was when an older save was made, 8 for an eighth. Emitters take it on as their own, and other times in it are converted.</param>
    public static void Read(World world, string json, int beatUnit = World.BeatUnit)
    {
        Grid? grid;
        try { grid = JsonSerializer.Deserialize<Grid>(json); }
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
