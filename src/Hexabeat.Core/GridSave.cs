using System.Text.Json;

namespace Hexabeat.Core;

/// <summary>What is on the grid as JSON, to keep between visits. The signals crossing it are not kept.</summary>
public static class GridSave
{
    // Kinds, directions and sounds go by name, so adding or reordering them leaves old saves good.
    private sealed record Grid(List<Engine?>? Engines, List<Note?>? Sounds);
    private sealed record Engine(int Q, int R, string? Kind, List<Facing?>? Ways, int Every = EngineTile.DefaultEvery, int Offset = 0, int Life = EngineTile.DefaultLife);
    private sealed record Facing(string? Dir, int Weight = 1);
    private sealed record Note(int Q, int R, string? Sound, int Pitch = 0, int Length = SoundTile.DefaultLength, string? Wave = null);

    /// <summary>What the tone was called when a sine was all it could be.</summary>
    private const string OldToneId = "sine";

    public static string Write(World world) => JsonSerializer.Serialize(new Grid(
        world.Engines.Select(e => (Engine?)new Engine(e.Key.Q, e.Key.R, e.Value.Kind.ToString(),
            e.Value.Ways.Select(w => (Facing?)new Facing(w.Dir.ToString(), w.Weight)).ToList(), e.Value.Every, e.Value.Offset, e.Value.Life)).ToList(),
        world.Sounds.Select(s => (Note?)new Note(s.Key.Q, s.Key.R, s.Value.Sound.Id, s.Value.Pitch, s.Value.Length, s.Value.Wave.ToString())).ToList()));

    /// <summary>
    /// Puts saved items on the grid. Settings out of range are brought within it, and items this version does not know
    /// are left out. Text that is not a save at all changes nothing.
    /// </summary>
    public static void Read(World world, string json)
    {
        Grid? grid;
        try { grid = JsonSerializer.Deserialize<Grid>(json); }
        catch (JsonException) { return; }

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
    }

    /// <summary>TryParse alone also takes numbers, whatever they are.</summary>
    private static bool Known<T>(string? name, out T value) where T : struct, Enum => Enum.TryParse(name, out value) && Enum.IsDefined(value);
}
