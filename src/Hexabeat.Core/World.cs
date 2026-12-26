namespace Hexabeat.Core;

/// <summary>A signal on its way across the grid.</summary>
/// <param name="Dir">The way it leaves its cell on the next step, unless that is off the grid.</param>
/// <param name="Left">Steps it has still to take before it dies.</param>
public sealed record Pulse(int Id, Hex At, HexDir Dir, int Left);

/// <summary>A sound set off by a pulse landing on its cell.</summary>
public sealed record Hit(Hex At, SoundTile Tile);

/// <summary>What there is to see and hear on one step.</summary>
public sealed record Frame(int Step, IReadOnlyList<Pulse> Pulses, IReadOnlyList<Hit> Hits);

/// <summary>
/// The grid, what is on it, and the signals crossing it. Knows nothing of real time: whoever owns it calls
/// <see cref="Advance"/> once a step.
/// </summary>
public sealed class World
{
    /// <summary>A step is half a beat. Step 0 is beat 1.</summary>
    public const int StepsPerBeat = 2;

    private readonly Dictionary<Hex, EngineTile> _engines = new();
    private readonly Dictionary<Hex, SoundTile> _sounds = new();
    private List<Pulse> _pulses = new();
    private int _nextStep;
    private int _nextPulseId;
    private readonly Random _random;

    /// <param name="radius">Rings of cells round the middle one.</param>
    /// <param name="random">What arrows choose with.</param>
    public World(int radius, Random? random = null)
    {
        _random = random ?? new Random();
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
    public IReadOnlyDictionary<Hex, SoundTile> Sounds => _sounds;

    /// <summary>Goes up whenever what is on the grid changes, so a caller can tell when to save it.</summary>
    public int Version { get; private set; }

    public bool Contains(Hex cell) => cell.Ring <= Radius;

    /// <summary>Puts an engine item on a cell, in place of any there already.</summary>
    public void SetEngine(Hex cell, EngineTile tile)
    {
        if (!Contains(cell)) return;
        _engines[cell] = tile;
        Version++;
    }

    /// <summary>Puts a sound on a cell, in place of any there already.</summary>
    public void SetSound(Hex cell, SoundTile tile)
    {
        if (!Contains(cell)) return;
        _sounds[cell] = tile;
        Version++;
    }

    public bool RemoveEngine(Hex cell) => Removed(_engines.Remove(cell));
    public bool RemoveSound(Hex cell) => Removed(_sounds.Remove(cell));

    private bool Removed(bool any)
    {
        if (any) Version++;
        return any;
    }

    /// <summary>
    /// One step: pulses at the end of their life go, the others move a cell, or back the way it came if that would take it off the grid, and emitters
    /// whose turn it is start a pulse on their own cell. Pulses on an arrow are pointed one of its ways. Then each cell
    /// with a pulse on it sets off its sound, once however many pulses landed there.
    /// </summary>
    public Frame Advance()
    {
        int step = _nextStep++;
        var pulses = _pulses.Where(p => p.Left > 0).Select(Move).Where(p => Contains(p.At)).ToList();
        foreach (var (cell, tile) in _engines)
        {
            if (tile.Kind == EngineKind.Emitter && tile.EmitsOn(step)) pulses.Add(new Pulse(_nextPulseId++, cell, tile.Dir, tile.Life));
        }
        for (int i = 0; i < pulses.Count; i++)
        {
            if (_engines.TryGetValue(pulses[i].At, out var tile) && tile.Kind == EngineKind.Arrow)
                pulses[i] = pulses[i] with { Dir = tile.Choose(_random) };
        }
        // Pulses on the same cell going the same way sound as one, so only the one with longest to live goes on.
        // However many emitters there are, that keeps the number of pulses down.
        pulses = pulses.OrderByDescending(p => p.Left).DistinctBy(p => (p.At, p.Dir)).ToList();
        _pulses = pulses;

        var hits = pulses.Select(p => p.At).Distinct()
            .Where(_sounds.ContainsKey).Select(at => new Hit(at, _sounds[at])).ToList();
        return new Frame(step, pulses, hits);
    }

    private Pulse Move(Pulse p)
    {
        var dir = Contains(p.At.Step(p.Dir)) ? p.Dir : p.Dir.Opposite();
        return p with { At = p.At.Step(dir), Dir = dir, Left = p.Left - 1 };
    }
}
