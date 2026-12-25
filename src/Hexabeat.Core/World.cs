namespace Hexabeat.Core;

/// <summary>A signal on its way across the grid.</summary>
public sealed record Pulse(int Id, Hex At, HexDir Dir);

/// <summary>A sound set off by a pulse landing on its cell.</summary>
public sealed record Hit(Hex At, Sound Sound);

/// <summary>What there is to see and hear on one step.</summary>
public sealed record Frame(int Step, IReadOnlyList<Pulse> Pulses, IReadOnlyList<Hit> Hits);

/// <summary>
/// The grid, what is on it, and the signals crossing it. Knows nothing of real time: whoever owns it calls
/// <see cref="Advance"/> once a step.
/// </summary>
public sealed class World
{
    /// <summary>Steps between one pulse of an emitter and its next. All emitters pulse on the same step.</summary>
    public const int EmitterInterval = 8;

    private readonly Dictionary<Hex, EngineTile> _engines = new();
    private readonly Dictionary<Hex, Sound> _sounds = new();
    private List<Pulse> _pulses = new();
    private int _nextStep;
    private int _nextPulseId;

    /// <param name="radius">Rings of cells round the middle one.</param>
    public World(int radius)
    {
        Radius = radius;
        Cells = (from r in Enumerable.Range(-radius, 2 * radius + 1)
                 from q in Enumerable.Range(-radius, 2 * radius + 1)
                 let cell = new Hex(q, r)
                 where Contains(cell)
                 select cell).ToArray();
    }

    public int Radius { get; }
    public IReadOnlyList<Hex> Cells { get; }
    /// <summary>A cell can hold one engine item and one sound at once.</summary>
    public IReadOnlyDictionary<Hex, EngineTile> Engines => _engines;
    public IReadOnlyDictionary<Hex, Sound> Sounds => _sounds;

    public bool Contains(Hex cell) => cell.Ring <= Radius;

    /// <summary>Puts an engine item on a cell, or turns it a sixth clockwise if that kind is there already.</summary>
    public void PlaceEngine(Hex cell, EngineKind kind)
    {
        if (!Contains(cell)) return;
        _engines[cell] = _engines.TryGetValue(cell, out var tile) && tile.Kind == kind
            ? tile with { Dir = tile.Dir.Clockwise() }
            : new EngineTile(kind, HexDir.E);
    }

    public void PlaceSound(Hex cell, Sound sound)
    {
        if (Contains(cell)) _sounds[cell] = sound;
    }

    public void RemoveEngine(Hex cell) => _engines.Remove(cell);
    public void RemoveSound(Hex cell) => _sounds.Remove(cell);

    /// <summary>
    /// One step: every pulse moves a cell and is gone if that takes it off the grid, emitters whose turn it is
    /// start a pulse on their own cell, then each cell with a pulse on it sets off its sound, once however many
    /// pulses landed there.
    /// </summary>
    public Frame Advance()
    {
        int step = _nextStep++;
        var pulses = _pulses.Select(p => p with { At = p.At.Step(p.Dir) }).Where(p => Contains(p.At)).ToList();
        if (step % EmitterInterval == 0)
        {
            foreach (var (cell, tile) in _engines)
            {
                if (tile.Kind == EngineKind.Emitter) pulses.Add(new Pulse(_nextPulseId++, cell, tile.Dir));
            }
        }
        _pulses = pulses;

        var hits = pulses.Select(p => p.At).Distinct()
            .Where(_sounds.ContainsKey).Select(at => new Hit(at, _sounds[at])).ToList();
        return new Frame(step, pulses, hits);
    }
}
