namespace Hexabeat.Core;

/// <summary>A signal on its way across the grid.</summary>
/// <param name="Dir">The way it leaves its cell next, unless there is no enabled cell that way.</param>
/// <param name="Left">Cells it has still to move before it dies.</param>
/// <param name="BeatSteps">Steps it spends on each cell.</param>
/// <param name="Landed">The step it came to its cell on. It only does anything there on that one.</param>
/// <param name="Leaves">The step it leaves its cell on, or <see cref="Waiting"/>. That is a beat after it landed, unless a pause holds it.</param>
public sealed record Pulse(int Id, Hex At, HexDir Dir, int Left, int BeatSteps, int Landed, int Leaves)
{
    /// <summary>It is on a pause until a cup lets it go.</summary>
    public const int Waiting = int.MaxValue;

    /// <summary>Whether a pause is holding it on a step. Once let go, it still has a beat to spend on its cell, as on any other.</summary>
    public bool HeldOn(int step) => Leaves - step > BeatSteps;
}

/// <summary>A sound set off by a pulse landing on its cell, and the effects linked to it.</summary>
public sealed record Hit(Hex At, SoundTile Tile, IReadOnlyList<AppliedEffect> Effects);

/// <summary>What there is to see and hear on one step.</summary>
/// <param name="Resting">The cells of kills that let signals pass on this step.</param>
/// <param name="Cups">How full each cup is over this step.</param>
public sealed record Frame(int Step, IReadOnlyList<Pulse> Pulses, IReadOnlyList<Hit> Hits, IReadOnlySet<Hex> Resting, IReadOnlyDictionary<Hex, CupBeat> Cups);

/// <summary>How full a cup is over a step, 0 to <see cref="EngineTile.FullCup"/>: from what signals landing on it bring it to, down to what it has drained to by the next.</summary>
/// <param name="Filled">A signal has just brought it up to its level.</param>
public readonly record struct CupBeat(double Level, double End, bool Filled = false);

/// <summary>
/// The grid, what is on it, and the signals crossing it. Knows nothing of real time: whoever owns it calls
/// <see cref="Advance"/> once a step. A step is as short as the shortest beat an emitter can have, and step 0 is beat 1 for all of them.
/// </summary>
public sealed class World
{
    /// <summary>The note a step is: 16 for a sixteenth.</summary>
    public const int StepUnit = 16;
    /// <summary>The note a beat is for all that has no beat unit of its own: sounds, kills and cups.</summary>
    public const int BeatUnit = 8;
    public const int StepsPerBeat = StepUnit / BeatUnit;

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
    /// <summary>Which cup sets off which emitter or pause, or moves which effect. There is always one of each there.</summary>
    private readonly HashSet<(Hex Cup, Hex Target)> _pours = new();
    /// <summary>How full each cup is that is not empty.</summary>
    private readonly Dictionary<Hex, double> _levels = new();
    /// <summary>Cups that have been full and are emptying, and how many more steps for.</summary>
    private readonly Dictionary<Hex, int> _emptying = new();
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

    /// <summary>Whether the next step is part way through a beat.</summary>
    public bool MidBeat => _nextStep % StepsPerBeat != 0;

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
        // Links and what is in a cup stay while its settings are edited.
        if (_engines.TryGetValue(cell, out var old) && old.Kind != tile.Kind) RemoveEngine(cell);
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
        if (!_engines.ContainsKey(cell)) return false;
        _pours.RemoveWhere(p => p.Cup == cell || p.Target == cell);
        _levels.Remove(cell);
        _emptying.Remove(cell);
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
        if (!_effects.ContainsKey(cell)) return false;
        _pours.RemoveWhere(p => p.Target == cell);
        _links.RemoveWhere(l => l.Effect == cell);
        _sweeps.RemoveWhere(s => s.Envelope == cell || s.Filter == cell);
        return Changed(_effects.Remove(cell));
    }

    /// <summary>Takes everything off the grid, signals too. Which cells are enabled stays as it is.</summary>
    public void Clear()
    {
        foreach (var cell in Cells)
        {
            RemoveEngine(cell);
            RemoveEffect(cell);
            RemoveSound(cell);
        }
        _pulses.Clear();
    }

    /// <summary>Whether there is nothing on the grid.</summary>
    public bool IsEmpty => _engines.Count == 0 && _sounds.Count == 0 && _effects.Count == 0;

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
            .Select(l => new AppliedEffect(l.Effect, _effects[l.Effect], HeightOf(l.Effect),
                Sweeps.Where(s => s.Filter == l.Effect).Select(s => new AppliedEnvelope(_effects[s.Envelope].Envelope, HeightOf(s.Envelope))).ToArray(),
                CupsOn(l.Effect).Any())).ToArray();

    private double HeightOf(Hex effect)
    {
        var cups = CupsOn(effect).ToList();
        return cups.Count == 0 ? 1 : _effects[effect].Envelope.HeightAt(Math.Min(1, cups.Sum(LevelOf) / EngineTile.FullCup));
    }

    /// <summary>The cups linked to emitters, pauses and effects.</summary>
    public IReadOnlyCollection<(Hex Cup, Hex Target)> Pours => _pours;

    /// <summary>The cups linked to an emitter, pause or effect, always in the same order. Several on an effect add up, to no more than one full one.</summary>
    public IEnumerable<Hex> CupsOn(Hex target) => _pours.Where(p => p.Target == target).Select(p => p.Cup).OrderBy(c => (c.R, c.Q));

    /// <summary>How full a cup is, 0 to <see cref="EngineTile.FullCup"/>.</summary>
    public double LevelOf(Hex cup) => _levels.GetValueOrDefault(cup);

    private bool IsKind(Hex cell, EngineKind kind) => _engines.TryGetValue(cell, out var tile) && tile.Kind == kind;

    /// <summary>Whether these cells hold a cup and something for it to set off or move.</summary>
    public bool CanPour(Hex cup, Hex target) => IsKind(cup, EngineKind.Cup) && (IsKind(target, EngineKind.Emitter) || IsKind(target, EngineKind.Pause) || _effects.ContainsKey(target));

    /// <summary>Links a cup to an emitter, pause or effect, or unlinks it. Returns whether that changed anything.</summary>
    public bool SetPouring(Hex cup, Hex target, bool linked) =>
        CanPour(cup, target) && Changed(linked ? _pours.Add((cup, target)) : _pours.Remove((cup, target)));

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

    /// <summary>Moves an engine item to a cell with nothing in its middle, keeping its links and what is in a cup.</summary>
    public void MoveEngine(Hex from, Hex to)
    {
        if (!Contains(to) || _effects.ContainsKey(to) || _engines.ContainsKey(to) || !_engines.TryGetValue(from, out var tile)) return;
        var pours = _pours.Where(p => p.Cup == from || p.Target == from).ToList();
        double level = LevelOf(from);
        int emptying = _emptying.GetValueOrDefault(from);
        RemoveEngine(from);
        SetEngine(to, tile);
        if (level > 0) _levels[to] = level;
        if (emptying > 0) _emptying[to] = emptying;
        foreach (var (cup, target) in pours) SetPouring(cup == from ? to : cup, target == from ? to : target, true);
    }

    /// <summary>Moves an effect to a cell with nothing in its middle, keeping its links.</summary>
    public void MoveEffect(Hex from, Hex to)
    {
        if (!Contains(to) || _effects.ContainsKey(to) || _engines.ContainsKey(to) || !_effects.TryGetValue(from, out var tile)) return;
        var sounds = _links.Where(l => l.Effect == from).Select(l => l.Sound).ToList();
        var sweeps = _sweeps.Where(s => s.Envelope == from || s.Filter == from).ToList();
        var cups = CupsOn(from).ToList();
        RemoveEffect(from);
        SetEffect(to, tile);
        foreach (var cup in cups) SetPouring(cup, to, true);
        foreach (var (envelope, filter) in sweeps) SetSweeping(envelope == from ? to : envelope, filter == from ? to : filter, true);
        foreach (var sound in sounds) SetLinked(to, sound, true);
    }

    private bool Changed(bool any)
    {
        if (any) Version++;
        return any;
    }

    /// <summary>
    /// One step. Of the pulses that have been on their cell for a beat of their own, those at the end of their life go and the others move a cell, or back the way they came if the next is disabled or off the grid,
    /// and emitters on enabled cells whose turn it is start a pulse on their own cell. The rest is only for pulses that came to their cell on this step. Those on an arrow are pointed one of its ways, at random or the next in turn. Those on a kill
    /// that is not resting go no further. Each on a cup adds to it, and one that fills up sets off the emitters linked to it, which otherwise keep quiet,
    /// and lets go of what the pauses linked to it hold. Those on a pause are held for a time, or until then.
    /// Then each cell one landed on sets off its sound, once however many did.
    /// </summary>
    public Frame Advance()
    {
        int step = _nextStep++;
        for (int i = 0; i < _pulses.Count; i++) _pulses[i] = Unheld(_pulses[i], step);
        var pulses = _pulses.Where(p => p.Left > 0 || !IsDue(p, step)).Select(p => IsDue(p, step) ? Move(p, step) : p).ToList();
        foreach (var (cell, tile) in _engines)
        {
            if (tile.Kind == EngineKind.Emitter && tile.EmitsOn(step) && !CupsOn(cell).Any()) Emit(cell, tile, pulses, step);
        }
        var cups = FillCups(pulses, step, out var opened);
        // Before any kill this step, so signals that land on one together all die.
        var resting = _killedOn.Where(k => step - k.Value <= _engines[k.Key].Rest * StepsPerBeat).Select(k => k.Key).ToHashSet();
        for (int i = 0; i < pulses.Count; i++)
        {
            if (pulses[i].Landed != step) continue;
            var at = pulses[i].At;
            // One that dies here anyway goes nowhere, so it does not use up a turn or set a kill resting.
            if (pulses[i].Left == 0 || !_engines.TryGetValue(at, out var tile)) continue;
            if (tile.Kind == EngineKind.Arrow) pulses[i] = pulses[i] with { Dir = tile.Sequential ? NextInTurn(at, tile) : tile.Choose(_random) };
            else if (tile.Kind == EngineKind.Kill && !resting.Contains(at))
            {
                // It is still there for a beat, so it is seen to land and plays any sound.
                pulses[i] = pulses[i] with { Left = 0 };
                _killedOn[at] = step;
            }
            else if (tile.Kind == EngineKind.Pause)
            {
                // One that lands just as a cup lets the others go is let go with them.
                if (!CupsOn(at).Any()) pulses[i] = pulses[i] with { Leaves = pulses[i].Leaves + _random.Next(tile.HoldMin, tile.HoldMax + 1) * pulses[i].BeatSteps };
                else if (!opened.Contains(at)) pulses[i] = pulses[i] with { Leaves = Pulse.Waiting };
            }
        }
        // Pulses on the same cell going the same way in time with each other sound as one, so only the one with longest to live goes on.
        // However many emitters there are, and however long a pause waits for its cup, that keeps the number of pulses down.
        pulses = pulses.OrderByDescending(p => p.Left).GroupBy(p => (p.At, p.Dir, p.BeatSteps, p.Leaves))
            .Select(g => g.First() with { Landed = g.Max(p => p.Landed) }).ToList();
        _pulses = pulses;

        var hits = pulses.Where(p => p.Landed == step).Select(p => p.At).Distinct()
            .Where(_sounds.ContainsKey).Select(at => new Hit(at, _sounds[at], EffectsOn(at))).ToList();
        // Effects on those notes went by how full the cups were as they landed.
        foreach (var (cell, beat) in cups) _levels[cell] = beat.End;
        return new Frame(step, pulses, hits, resting, cups);
    }

    private void Emit(Hex cell, EngineTile emitter, List<Pulse> pulses, int step)
    {
        if (IsEnabled(cell)) pulses.Add(new Pulse(_nextPulseId++, cell, emitter.Dir, emitter.Life, emitter.BeatSteps, step, step + emitter.BeatSteps));
    }

    /// <summary>Fills every cup by the pulses landing on it, and adds those of the emitters that sets off. They start on their own cells, so never fill another. Pulses held on the pauses it sets off leave a beat later, in time with those.</summary>
    /// <param name="opened">The pauses set off.</param>
    private Dictionary<Hex, CupBeat> FillCups(List<Pulse> pulses, int step, out HashSet<Hex> opened)
    {
        opened = new();
        var landed = pulses.Where(p => p.Landed == step).ToLookup(p => p.At);
        var cups = new Dictionary<Hex, CupBeat>();
        foreach (var (cell, tile) in _engines)
        {
            if (tile.Kind != EngineKind.Cup) continue;
            double was = LevelOf(cell), level = Math.Min(EngineTile.FullCup, was + tile.Fill * landed[cell].Count());
            bool full = level == EngineTile.FullCup;
            _levels[cell] = level;
            if (full && !tile.StaysFull) _emptying[cell] = StepsPerBeat;
            bool emptying = _emptying.Remove(cell, out int steps);
            if (steps > 1) _emptying[cell] = steps - 1;
            double drained = (emptying ? EngineTile.FullCup : tile.Decay) / (double)StepsPerBeat;
            cups[cell] = new(level, Math.Max(0, level - drained), level > was);
            if (!full || was == EngineTile.FullCup) continue;
            foreach (var (_, target) in _pours.Where(p => p.Cup == cell))
            {
                if (!_engines.TryGetValue(target, out var set)) continue;
                if (set.Kind == EngineKind.Pause) opened.Add(target);
                else Emit(target, set, pulses, step);
            }
        }
        for (int i = 0; i < pulses.Count; i++)
        {
            if (pulses[i].Leaves == Pulse.Waiting && opened.Contains(pulses[i].At)) pulses[i] = pulses[i] with { Leaves = step + pulses[i].BeatSteps };
        }
        return cups;
    }

    private HexDir NextInTurn(Hex cell, EngineTile arrow)
    {
        // There may be fewer ways than when this was set.
        int turn = _turns.GetValueOrDefault(cell) % arrow.Ways.Count;
        _turns[cell] = turn + 1;
        return arrow.Ways[turn].Dir;
    }

    /// <summary>A pulse whose pause has gone, or has no cup left to wait for, leaves on the next of its own beats. Any other is as it was.</summary>
    private Pulse Unheld(Pulse p, int step)
    {
        if (!p.HeldOn(step - 1) || (IsKind(p.At, EngineKind.Pause) && (p.Leaves != Pulse.Waiting || CupsOn(p.At).Any()))) return p;
        int late = (step - p.Landed) % p.BeatSteps;
        return p with { Leaves = late == 0 ? step : step + p.BeatSteps - late };
    }

    private static bool IsDue(Pulse p, int step) => step >= p.Leaves;

    private Pulse Move(Pulse p, int step)
    {
        var dir = IsEnabled(p.At.Step(p.Dir)) ? p.Dir : p.Dir.Opposite();
        var to = p.At.Step(dir);
        // Shut in on both sides, it turns round where it is.
        return p with { At = IsEnabled(to) ? to : p.At, Dir = dir, Left = p.Left - 1, Landed = step, Leaves = step + p.BeatSteps };
    }
}
