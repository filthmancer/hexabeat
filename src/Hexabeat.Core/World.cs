namespace Hexabeat.Core;

/// <summary>A signal on its way across the grid.</summary>
/// <param name="Dir">The way it leaves its cell on the next step, unless there is no enabled cell that way.</param>
/// <param name="Left">Steps it has still to take before it dies.</param>
public sealed record Pulse(int Id, Hex At, HexDir Dir, int Left);

/// <summary>A sound set off by a pulse landing on its cell, and the effects linked to it.</summary>
public sealed record Hit(Hex At, SoundTile Tile, IReadOnlyList<AppliedEffect> Effects);

/// <summary>What there is to see and hear on one step.</summary>
/// <param name="Resting">The cells of kills that let signals pass on this step.</param>
public sealed record Frame(int Step, IReadOnlyList<Pulse> Pulses, IReadOnlyList<Hit> Hits, IReadOnlySet<Hex> Resting);

/// <summary>
/// The grid, what is on it, and the signals crossing it. Knows nothing of real time: whoever owns it calls
/// <see cref="Advance"/> once a step. A step is one beat, and step 0 is beat 1.
/// </summary>
public sealed class World
{
    private readonly Dictionary<Hex, EngineTile> _engines = new();
    private readonly Dictionary<Hex, SoundTile> _sounds = new();
    private readonly Dictionary<Hex, EffectTile> _effects = new();
    /// <summary>Which effect changes which sound, by their cells. There is always one of each there.</summary>
    private readonly HashSet<(Hex Effect, Hex Sound)> _links = new();
    /// <summary>
    /// Which effect moves which other's cutoff. It only does while the one is an ADSR and the other a filter, but
    /// the link is kept, so switching an effect over and back leaves it as it was.
    /// </summary>
    private readonly HashSet<(Hex Envelope, Hex Filter)> _sweeps = new();
    private readonly HashSet<Hex> _disabled;
    /// <summary>Which of its ways each sequential arrow sends the next signal, once it has sent one.</summary>
    private readonly Dictionary<Hex, int> _turns = new();
    /// <summary>The step each kill last killed on.</summary>
    private readonly Dictionary<Hex, int> _killedOn = new();
    private List<Pulse> _pulses = new();
    private int _nextStep;
    private int _nextPulseId;
    private readonly Random _random;

    /// <param name="radius">Rings of cells round the middle one, which start enabled.</param>
    /// <param name="extraRows">Rows to add above and below those. With any, every row is as wide as the middle one, and the cells outside the rings start disabled.</param>
    /// <param name="random">What arrows choose with.</param>
    public World(int radius, int extraRows = 0, Random? random = null)
    {
        _random = random ?? new Random();
        Radius = radius;
        Rows = radius + extraRows;
        int reach = radius + Rows;
        Cells = (from r in Enumerable.Range(-Rows, 2 * Rows + 1)
                 from q in Enumerable.Range(-reach, 2 * reach + 1)
                 let cell = new Hex(q, r)
                 where Contains(cell)
                 select cell).ToArray();
        _disabled = Cells.Where(c => !StartsEnabled(c)).ToHashSet();
    }

    public int Radius { get; }
    /// <summary>Rows above the middle one, and below it.</summary>
    public int Rows { get; }
    public IReadOnlyList<Hex> Cells { get; }
    /// <summary>A cell can hold one sound, and in its middle either an engine item or an effect.</summary>
    public IReadOnlyDictionary<Hex, EngineTile> Engines => _engines;
    public IReadOnlyDictionary<Hex, SoundTile> Sounds => _sounds;
    public IReadOnlyDictionary<Hex, EffectTile> Effects => _effects;
    public IReadOnlyCollection<(Hex Effect, Hex Sound)> Links => _links;
    /// <summary>The ADSR effects linked to filters.</summary>
    public IEnumerable<(Hex Envelope, Hex Filter)> Sweeps => _sweeps.Where(s => CanSweep(s.Envelope, s.Filter));

    /// <summary>Goes up whenever what is on the grid changes, so a caller can tell when to save it.</summary>
    public int Version { get; private set; }

    /// <summary>Whether a cell is on the grid, enabled or not.</summary>
    public bool Contains(Hex cell) => Rows == Radius ? cell.Ring <= Radius : Math.Abs(cell.R) <= Rows && Math.Abs(2 * cell.Q + cell.R) <= 2 * Radius;

    /// <summary>
    /// Whether signals can be on a cell. They turn back at a disabled one as they do at the side of the grid. What is on
    /// it stays there, but its emitter sends nothing. An effect needs no signals, so it works all the same.
    /// </summary>
    public bool IsEnabled(Hex cell) => Contains(cell) && !_disabled.Contains(cell);

    /// <summary>Whether a cell is enabled on a new grid.</summary>
    public bool StartsEnabled(Hex cell) => cell.Ring <= Radius;

    /// <summary>Enables or disables a cell. Signals on one that is disabled go.</summary>
    public void SetEnabled(Hex cell, bool enabled)
    {
        if (!Contains(cell) || !Changed(enabled ? _disabled.Remove(cell) : _disabled.Add(cell))) return;
        if (!enabled) _pulses.RemoveAll(p => p.At == cell);
    }

    /// <summary>Puts an engine item on a cell, in place of any there already, or of an effect.</summary>
    public void SetEngine(Hex cell, EngineTile tile)
    {
        if (!Contains(cell)) return;
        RemoveEffect(cell);
        // A sequential arrow keeps its place while its directions are edited.
        if (!tile.Sequential) _turns.Remove(cell);
        // And a kill goes on resting while how long for is.
        if (tile.Kind != EngineKind.Kill) _killedOn.Remove(cell);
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

    /// <summary>Puts an effect on a cell, in place of any engine item there. In place of another effect, it takes over its links.</summary>
    public void SetEffect(Hex cell, EffectTile tile)
    {
        if (!Contains(cell)) return;
        RemoveEngine(cell);
        _effects[cell] = tile;
        Version++;
    }

    public bool RemoveEngine(Hex cell)
    {
        _turns.Remove(cell);
        _killedOn.Remove(cell);
        return Changed(_engines.Remove(cell));
    }

    public bool RemoveSound(Hex cell)
    {
        _links.RemoveWhere(l => l.Sound == cell);
        return Changed(_sounds.Remove(cell));
    }

    public bool RemoveEffect(Hex cell)
    {
        _links.RemoveWhere(l => l.Effect == cell);
        _sweeps.RemoveWhere(s => s.Envelope == cell || s.Filter == cell);
        return Changed(_effects.Remove(cell));
    }

    public bool Linked(Hex effect, Hex sound) => _links.Contains((effect, sound));

    /// <summary>Links an effect to a sound, or unlinks it. Returns whether that changed anything.</summary>
    public bool SetLinked(Hex effect, Hex sound, bool linked)
    {
        if (!_effects.ContainsKey(effect) || !_sounds.ContainsKey(sound)) return false;
        return Changed(linked ? _links.Add((effect, sound)) : _links.Remove((effect, sound)));
    }

    /// <summary>Every effect linked to the sound on a cell, always in the same order. They all apply.</summary>
    public IReadOnlyList<AppliedEffect> EffectsOn(Hex sound) =>
        _links.Where(l => l.Sound == sound).OrderBy(l => l.Effect.R).ThenBy(l => l.Effect.Q)
            .Select(l => new AppliedEffect(_effects[l.Effect], Sweeps.Where(s => s.Filter == l.Effect).Select(s => _effects[s.Envelope].Envelope).ToArray())).ToArray();

    /// <summary>Whether these cells hold an ADSR and a filter for it to sweep.</summary>
    public bool CanSweep(Hex envelope, Hex filter) =>
        _effects.TryGetValue(envelope, out var e) && e.Kind == EffectKind.Adsr && _effects.TryGetValue(filter, out var f) && f.Kind == EffectKind.Filter;

    public bool Sweeping(Hex envelope, Hex filter) => _sweeps.Contains((envelope, filter)) && CanSweep(envelope, filter);

    /// <summary>Links one effect to another, to sweep it, or unlinks it. Returns whether that changed anything.</summary>
    public bool SetSweeping(Hex envelope, Hex filter, bool linked)
    {
        if (envelope == filter || !_effects.ContainsKey(envelope) || !_effects.ContainsKey(filter)) return false;
        return Changed(linked ? _sweeps.Add((envelope, filter)) : _sweeps.Remove((envelope, filter)));
    }

    /// <summary>The sounds an effect has a part in, its own first and then those of the filters it sweeps.</summary>
    public IEnumerable<Hex> SoundsOf(Hex effect) => new[] { effect }.Concat(Sweeps.Where(s => s.Envelope == effect).Select(s => s.Filter))
        .SelectMany(e => _links.Where(l => l.Effect == e).Select(l => l.Sound).OrderBy(s => (s.R, s.Q))).Distinct();

    /// <summary>Every link between effects, for saving, whether or not it does anything as they are now.</summary>
    internal IEnumerable<Hex> SweptBy(Hex effect) => _sweeps.Where(s => s.Envelope == effect).Select(s => s.Filter);

    /// <summary>Moves a sound to a cell with none, keeping its links.</summary>
    public void MoveSound(Hex from, Hex to)
    {
        if (!Contains(to) || _sounds.ContainsKey(to) || !_sounds.TryGetValue(from, out var tile)) return;
        var effects = _links.Where(l => l.Sound == from).Select(l => l.Effect).ToList();
        RemoveSound(from);
        SetSound(to, tile);
        foreach (var effect in effects) SetLinked(effect, to, true);
    }

    /// <summary>Moves an effect to a cell with nothing in its middle, keeping its links.</summary>
    public void MoveEffect(Hex from, Hex to)
    {
        if (!Contains(to) || _effects.ContainsKey(to) || _engines.ContainsKey(to) || !_effects.TryGetValue(from, out var tile)) return;
        var sounds = _links.Where(l => l.Effect == from).Select(l => l.Sound).ToList();
        var sweeps = _sweeps.Where(s => s.Envelope == from || s.Filter == from).ToList();
        RemoveEffect(from);
        SetEffect(to, tile);
        foreach (var (envelope, filter) in sweeps) SetSweeping(envelope == from ? to : envelope, filter == from ? to : filter, true);
        foreach (var sound in sounds) SetLinked(to, sound, true);
    }

    private bool Changed(bool any)
    {
        if (any) Version++;
        return any;
    }

    /// <summary>
    /// One step: pulses at the end of their life go, the others move a cell, or back the way they came if the next is disabled or off the grid,
    /// and emitters on enabled cells whose turn it is start a pulse on their own cell. Pulses on an arrow are pointed one of its ways, at random or the next in turn. Those on a kill
    /// that is not resting go no further. Then each cell with a pulse on it sets off its sound, once however many pulses landed there.
    /// </summary>
    public Frame Advance()
    {
        int step = _nextStep++;
        var pulses = _pulses.Where(p => p.Left > 0).Select(Move).ToList();
        foreach (var (cell, tile) in _engines)
        {
            if (tile.Kind == EngineKind.Emitter && tile.EmitsOn(step) && IsEnabled(cell)) pulses.Add(new Pulse(_nextPulseId++, cell, tile.Dir, tile.Life));
        }
        // Before any kill this step, so signals that land on one together all die.
        var resting = _killedOn.Where(k => step - k.Value <= _engines[k.Key].Rest).Select(k => k.Key).ToHashSet();
        for (int i = 0; i < pulses.Count; i++)
        {
            var at = pulses[i].At;
            // One that dies here anyway goes nowhere, so it does not use up a turn or set a kill resting.
            if (pulses[i].Left == 0 || !_engines.TryGetValue(at, out var tile)) continue;
            if (tile.Kind == EngineKind.Arrow) pulses[i] = pulses[i] with { Dir = tile.Sequential ? NextInTurn(at, tile) : tile.Choose(_random) };
            else if (tile.Kind == EngineKind.Kill && !resting.Contains(at))
            {
                // It is still there for this step, so it is seen to land and plays any sound.
                pulses[i] = pulses[i] with { Left = 0 };
                _killedOn[at] = step;
            }
        }
        // Pulses on the same cell going the same way sound as one, so only the one with longest to live goes on.
        // However many emitters there are, that keeps the number of pulses down.
        pulses = pulses.OrderByDescending(p => p.Left).DistinctBy(p => (p.At, p.Dir)).ToList();
        _pulses = pulses;

        var hits = pulses.Select(p => p.At).Distinct()
            .Where(_sounds.ContainsKey).Select(at => new Hit(at, _sounds[at], EffectsOn(at))).ToList();
        return new Frame(step, pulses, hits, resting);
    }

    private HexDir NextInTurn(Hex cell, EngineTile arrow)
    {
        // There may be fewer ways than when this was set.
        int turn = _turns.GetValueOrDefault(cell) % arrow.Ways.Count;
        _turns[cell] = turn + 1;
        return arrow.Ways[turn].Dir;
    }

    private Pulse Move(Pulse p)
    {
        var dir = IsEnabled(p.At.Step(p.Dir)) ? p.Dir : p.Dir.Opposite();
        var to = p.At.Step(dir);
        // Shut in on both sides, it turns round where it is.
        return p with { At = IsEnabled(to) ? to : p.At, Dir = dir, Left = p.Left - 1 };
    }
}
