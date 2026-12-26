using System.Text.Json;

namespace Hexabeat.Core;

/// <summary>What is on the grid as JSON, to keep between visits. The signals crossing it are not kept.</summary>
public static class GridSave
{
    // Kinds, directions and sounds go by name, so adding or reordering them leaves old saves good.
    private sealed record Grid(List<Engine?>? Engines, List<Note?>? Sounds, List<Effect?>? Effects = null, List<Switched?>? Cells = null);
    /// <summary>A cell that is not as it is on a new grid.</summary>
    private sealed record Switched(int Q, int R, bool Enabled);
    private sealed record Engine(int Q, int R, string? Kind, List<Facing?>? Ways, int Every = EngineTile.DefaultEvery, int Offset = 0, int Life = EngineTile.DefaultLife);
    private sealed record Facing(string? Dir, int Weight = 1);
    private sealed record Note(int Q, int R, string? Sound, int Pitch = 0, int Length = SoundTile.DefaultLength, string? Wave = null);
    private sealed record Effect(int Q, int R, string? Kind, Envelope? Envelope, FilterSave? Filter, List<Cell?>? Links);
    private sealed record FilterSave(string? Type, int Cutoff, int Resonance);
    private sealed record Cell(int Q, int R);

    /// <summary>What the tone was called when a sine was all it could be.</summary>
    private const string OldToneId = "sine";

    public static string Write(World world) => JsonSerializer.Serialize(new Grid(
        world.Engines.Select(e => (Engine?)new Engine(e.Key.Q, e.Key.R, e.Value.Kind.ToString(),
            e.Value.Ways.Select(w => (Facing?)new Facing(w.Dir.ToString(), w.Weight)).ToList(), e.Value.Every, e.Value.Offset, e.Value.Life)).ToList(),
        world.Sounds.Select(s => (Note?)new Note(s.Key.Q, s.Key.R, s.Value.Sound.Id, s.Value.Pitch, s.Value.Length, s.Value.Wave.ToString())).ToList(),
        world.Effects.Select(e => (Effect?)new Effect(e.Key.Q, e.Key.R, e.Value.Kind.ToString(), e.Value.Envelope,
            new(e.Value.Filter.Type.ToString(), e.Value.Filter.Cutoff, e.Value.Filter.Resonance),
            world.Links.Where(l => l.Effect == e.Key).Select(l => (Cell?)new Cell(l.Sound.Q, l.Sound.R)).ToList())).ToList(),
        world.Cells.Where(c => world.IsEnabled(c) != world.StartsEnabled(c)).Select(c => (Switched?)new Switched(c.Q, c.R, world.IsEnabled(c))).ToList()));

    /// <summary>
    /// Puts saved items on the grid. Settings out of range are brought within it, and items this version does not know
    /// are left out. Text that is not a save at all changes nothing.
    /// </summary>
    public static void Read(World world, string json)
    {
        Grid? grid;
        try { grid = JsonSerializer.Deserialize<Grid>(json); }
        catch (JsonException) { return; }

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
            int every = Math.Clamp(e.Every, 1, EngineTile.MaxEvery);
            world.SetEngine(new(e.Q, e.R), new EngineTile(kind, kind == EngineKind.Arrow ? ways.ToArray() : new[] { ways[0] },
                every, Math.Clamp(e.Offset, 0, every - 1), Math.Clamp(e.Life, 1, EngineTile.MaxLife)));
        }
        foreach (var s in grid?.Sounds ?? new())
        {
            if (s is null || Sound.All.FirstOrDefault(x => x.Id == (s.Sound == OldToneId ? Sound.Tone.Id : s.Sound)) is not { } sound) continue;
            world.SetSound(new(s.Q, s.R), new SoundTile(sound,
                Math.Clamp(s.Pitch, SoundTile.MinPitch, SoundTile.MaxPitch), Math.Clamp(s.Length, 1, SoundTile.MaxLength),
                Known(s.Wave, out Wave wave) ? wave : Wave.Sine));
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
                        Math.Clamp(v.Sustain, 0, Envelope.MaxSustain), Math.Clamp(v.Release, 0, Envelope.MaxTime)),
                };
            }
            if (e.Filter is { } f && Known(f.Type, out FilterType type))
            {
                tile = tile with { Filter = new(type, Math.Clamp(f.Cutoff, 0, Filter.MaxCutoff), Math.Clamp(f.Resonance, 0, Filter.MaxResonance)) };
            }
            var at = new Hex(e.Q, e.R);
            world.SetEffect(at, tile);
            foreach (var link in e.Links ?? new())
            {
                if (link is not null) world.SetLinked(at, new(link.Q, link.R), true);
            }
        }
    }

    /// <summary>TryParse alone also takes numbers, whatever they are.</summary>
    private static bool Known<T>(string? name, out T value) where T : struct, Enum => Enum.TryParse(name, out value) && Enum.IsDefined(value);
}
