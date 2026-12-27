namespace Hexabeat.Core;

/// <summary>What pressing the board does while it is held. With no tool held, pressing selects.</summary>
public abstract record Tool;
public sealed record EngineTool(EngineKind Kind) : Tool;
public sealed record SoundTool(Sound Sound) : Tool;
public sealed record EffectTool : Tool;
/// <summary>Clears whole cells.</summary>
public sealed record TrashTool : Tool;
/// <summary>Enables and disables cells.</summary>
public sealed record CellTool : Tool;

/// <summary>What a cell can hold. An engine item and an effect both go in the middle, so there is only ever one of those.</summary>
public enum Layer { Engine, Sound, Effect }

/// <summary>One item on the board.</summary>
public sealed record Selection(Hex At, Layer Layer);

/// <summary>
/// Placing, selecting and moving items, much as in Cloak and Adder's room editor, but a tool places one item and is put down.
/// Takes presses and drags as cells; where they are on screen is the caller's business.
/// </summary>
public sealed class Editor
{
    private readonly World _world;
    private readonly Dictionary<EngineKind, EngineTile> _engineBrushes =
        Enum.GetValues<EngineKind>().ToDictionary(k => k, k => new EngineTile(k));
    private readonly Dictionary<Sound, SoundTile> _soundBrushes = Sound.All.ToDictionary(s => s, s => new SoundTile(s));

    private EffectTile _effectBrush = new();

    private Selection? _selected;
    /// <summary>Whether the press in progress is linking sounds or unlinking them, going by the first one it was on.</summary>
    private bool? _link;
    /// <summary>Whether the press in progress is enabling cells or disabling them, going by the first one it was on.</summary>
    private bool? _enable;
    private bool _pressed;
    /// <summary>The last cell the press in progress was over, so each is dealt with once.</summary>
    private Hex? _last;
    /// <summary>The press used up the held tool, which is put down when it is let go. Not a tool that places nothing, which stays.</summary>
    private bool _used;
    /// <summary>What that placed, to be selected then.</summary>
    private Selection? _placed;
    /// <summary>
    /// The way of an engine item that the drag points at the pointer: the item as it was at the press, which of its
    /// ways, and where that points now.
    /// </summary>
    private (Hex At, EngineTile Was, HexDir Way, HexDir Now)? _aim;
    /// <summary>The cell under a pressed direction node: letting go without dragging selects what is on it.</summary>
    private Hex? _under;
    /// <summary>The press was on the selection's own cell: letting go without dragging selects the next item there.</summary>
    private bool _cycle;

    public Editor(World world) => _world = world;

    public Tool? Tool { get; private set; }
    public Selection? Selected
    {
        get => _selected;
        private set
        {
            if (value != _selected) Linking = false;
            _selected = value;
        }
    }
    /// <summary>The selected effect or cup is being linked: pressing sounds, or filters for an ADSR, or emitters, pauses and effects for a cup, links or unlinks them.</summary>
    public bool Linking { get; private set; }
    /// <summary>Whether the held tool's settings show under its name. They do each time one is picked, but for the effect.</summary>
    public bool BrushOpen { get; set; }
    /// <summary>Whether a selected item's settings show under its name. One setting for every item.</summary>
    public bool SettingsOpen { get; set; }
    /// <summary>The selection is being dragged.</summary>
    public bool Moving { get; private set; }

    /// <summary>The sound this press selected or placed, whose pitch a drag up or down can set.</summary>
    public Hex? PressedSound { get; private set; }

    /// <summary>The selection was last dragged to a cell that already has something in its place, so it stayed behind.</summary>
    public bool Blocked { get; private set; }

    /// <summary>The engine item whose directions show as nodes: the selected one, or the one being aimed as it is placed.</summary>
    public Hex? Directed => _aim?.At ?? (Tool is null && Selected is { Layer: Layer.Engine } s && _world.Engines.TryGetValue(s.At, out var tile) && tile.Faces ? s.At : null);

    /// <summary>What a tool places, with the settings new ones get.</summary>
    public EngineTile Brush(EngineKind kind) => _engineBrushes[kind];
    public SoundTile Brush(Sound sound) => _soundBrushes[sound];
    public EffectTile EffectBrush => _effectBrush;
    public void SetBrush(EffectTile tile) => _effectBrush = tile;
    public void SetBrush(EngineTile tile) => _engineBrushes[tile.Kind] = tile;
    public void SetBrush(SoundTile tile) => _soundBrushes[tile.Sound] = tile;

    /// <summary>
    /// A tap on a tool. Tapping the held tool puts it down. The trash deletes the selection if there is one,
    /// and is otherwise a tool like the others.
    /// </summary>
    public void Pick(Tool tool)
    {
        if (Tool == tool) PutDown();
        else if (tool is TrashTool && Selected is not null) DeleteSelected();
        else
        {
            Tool = tool;
            // An effect's graph would cover half the grid, and can as well be set once it is placed.
            BrushOpen = tool is not EffectTool;
            Selected = null;
        }
    }

    public void PutDown() => Tool = null;

    /// <summary>Whether a tool places items, one to a press. The others stay in hand and work on every cell a press goes over.</summary>
    private static bool Places(Tool tool) => tool is not (TrashTool or CellTool);

    /// <summary>Whether an item is one that is linked to others: an effect or a cup.</summary>
    public bool Links(Selection item) => item.Layer == Layer.Effect || (item.Layer == Layer.Engine && IsCup(item.At));

    private bool IsCup(Hex cell) => _world.Engines.TryGetValue(cell, out var tile) && tile.Kind == EngineKind.Cup;

    /// <summary>Starts or stops linking the selected effect or cup.</summary>
    public void ToggleLinking() => Linking = !Linking && Tool is null && Selected is { } item && Links(item);

    /// <summary>Closes one thing: linking, the held tool's settings, the selection's settings, then the tool or the selection.</summary>
    public void Escape()
    {
        if (Linking) Linking = false;
        else if (Tool is not null && Places(Tool) && BrushOpen) BrushOpen = false;
        else if (Tool is null && Selected is not null && SettingsOpen) SettingsOpen = false;
        else { Tool = null; Selected = null; }
    }

    /// <summary>A press on the board. Null is a press off the grid.</summary>
    /// <param name="node">The selected engine item's direction node under the press, which goes before anything else there.</param>
    public void Press(Hex? cell, HexDir? node = null)
    {
        Release(cancelled: true);
        _pressed = true;
        Blocked = false;
        _last = cell;
        if (node is { } way && Tool is null && Selected is { Layer: Layer.Engine } sel && _world.Engines.TryGetValue(sel.At, out var tile))
        {
            _aim = (sel.At, tile, way, way);
            // The node of a cell on the side is partly over the cell itself.
            if (cell == sel.At) _cycle = true;
            else _under = cell;
            return;
        }
        if (Linking && Selected is { } source)
        {
            if (cell is { } target && CanLink(source.At, target))
            {
                _link = SwitchLink(source.At, target);
                return;
            }
            // Anywhere else ends it. An empty cell does no more than that, as it is likely a near miss.
            Linking = false;
            if (cell is not { } other || other == source.At || ItemsAt(other).Count == 0) return;
        }
        if (cell is not { } at || !_world.Contains(at))
        {
            if (Tool is null) Selected = null;
            return;
        }

        if (Tool is null)
        {
            if (Selected?.At == at) _cycle = true;
            else Selected = ItemsAt(at).FirstOrDefault();
            if (Selected is { Layer: Layer.Sound }) PressedSound = at;
        }
        else Use(Tool, at);
    }

    /// <summary>The first cell of a press with a tool.</summary>
    private void Use(Tool tool, Hex at)
    {
        Selected = null;
        // Pressing a cell that already has what the tool places removes it.
        _used = Places(tool);
        if (tool is CellTool) _enable = !_world.IsEnabled(at);
        if (!Remove(tool, at))
        {
            _placed = Apply(tool, at);
            if (tool is EngineTool t && Brush(t.Kind) is { Faces: true } tile) _aim = (at, tile, tile.Dir, tile.Dir);
            else if (tool is SoundTool) PressedSound = at;
        }
    }

    /// <summary>The press moving to another cell. Returns whether anything may have changed.</summary>
    public bool Drag(Hex? cell)
    {
        if (!_pressed || cell == _last) return false;
        _last = cell;
        _cycle = Blocked = false;
        _under = null;
        if (cell is not { } at) return false;

        if (_link is { } link) 
        {
            if (Selected is not { } effect) return false;
            if (IsCup(effect.At)) return _world.SetPouring(effect.At, at, link);
            // Both, if the cell has both.
            return _world.SetLinked(effect.At, at, link) | (_world.CanSweep(effect.At, at) && _world.SetSweeping(effect.At, at, link));
        }

        // Aiming works from off the grid too, or an emitter at the edge could not be aimed out of it.
        if (_aim is { } aim)
        {
            if (aim.At.Towards(at) is not { } dir || dir == aim.Now || !_world.Engines.ContainsKey(aim.At)) return false;
            // Always from how it was at the press, so ways the drag passes over go back to their places.
            _world.SetEngine(aim.At, aim.Was.Aimed(aim.Way, dir));
            _aim = aim with { Now = dir };
            return true;
        }
        if (!_world.Contains(at)) return false;
        if (Tool is null) return MoveSelected(at);
        // Items go down one to a press. Only tools that place nothing go on over other cells.
        if (Places(Tool)) return false;
        Apply(Tool, at);
        return true;
    }

    /// <summary>Sets the pitch of <see cref="PressedSound"/>, as near as its range allows. Returns the sound if that changed it.</summary>
    public SoundTile? DragPitch(int pitch)
    {
        // The press is a drag now, not a tap.
        _cycle = false;
        pitch = Math.Clamp(pitch, SoundTile.MinPitch, SoundTile.MaxPitch);
        if (PressedSound is not { } at || !_world.Sounds.TryGetValue(at, out var tile) || tile.Pitch == pitch) return null;
        tile = tile with { Pitch = pitch };
        _world.SetSound(at, tile);
        return tile;
    }

    public void Release(bool cancelled = false)
    {
        if (_cycle && !cancelled && Selected is { } sel)
        {
            var items = ItemsAt(sel.At);
            Selected = items.Count == 0 ? null : items[(items.IndexOf(sel) + 1) % items.Count];
        }
        if (_under is { } under && !cancelled && ItemsAt(under).FirstOrDefault() is { } item) Selected = item;
        if (_used)
        {
            PutDown();
            SelectPlaced(_placed);
        }
        _placed = null;
        _pressed = _used = _cycle = Moving = false;
        _last = _under = PressedSound = null;
        _aim = null;
        _link = _enable = null;
    }

    /// <summary>A new effect or cup does nothing until it is linked, so that comes next, if there is anything to link it to.</summary>
    private void SelectPlaced(Selection? placed)
    {
        Selected = placed;
        Linking = placed is not null && Links(placed) && HasTargets(placed.At);
    }

    /// <summary>Whether there is anything on the grid to link an effect or cup to.</summary>
    public bool HasTargets(Hex source) => _world.Cells.Any(c => CanLink(source, c));

    private bool CanLink(Hex source, Hex target) => IsCup(source) ? _world.CanPour(source, target) : _world.Sounds.ContainsKey(target) || _world.CanSweep(source, target);

    /// <summary>
    /// Links what is on a cell, or unlinks it. On a cell with both a filter and a sound, each press goes on to the next
    /// of the filter, the sound, both and neither. Returns whether it left any linked.
    /// </summary>
    private bool SwitchLink(Hex effect, Hex target)
    {
        // Setting a link that is there already changes nothing.
        if (IsCup(effect)) return _world.SetPouring(effect, target, true) || !_world.SetPouring(effect, target, false);
        bool sound = _world.Linked(effect, target), filter = _world.Sweeping(effect, target);
        (sound, filter) = (_world.Sounds.ContainsKey(target), _world.CanSweep(effect, target)) switch
        {
            (true, false) => (!sound, false),
            (false, true) => (false, !filter),
            _ => (sound != filter, !filter),
        };
        _world.SetLinked(effect, target, sound);
        if (_world.CanSweep(effect, target)) _world.SetSweeping(effect, target, filter);
        return sound || filter;
    }

    /// <summary>A tool dragged from its panel onto a cell. The new item is selected.</summary>
    public void Drop(Tool tool, Hex cell)
    {
        if (!_world.Contains(cell)) return;
        if (Places(tool)) PutDown();
        SelectPlaced(Apply(tool, cell));
    }

    public void DeleteSelected()
    {
        if (Selected is not { } sel) return;
        switch (sel.Layer)
        {
            case Layer.Engine: _world.RemoveEngine(sel.At); break;
            case Layer.Sound: _world.RemoveSound(sel.At); break;
            default: _world.RemoveEffect(sel.At); break;
        }
        Selected = null;
    }

    /// <summary>Takes everything off the grid, ending any press in progress.</summary>
    public void Clear()
    {
        Release(cancelled: true);
        Selected = null;
        _world.Clear();
    }

    /// <summary>Takes up the tool for the selected item, set to place another with the same settings.</summary>
    public void CopySelected()
    {
        if (Selected is not { } sel) return;
        if (sel.Layer == Layer.Engine && _world.Engines.TryGetValue(sel.At, out var engine))
        {
            SetBrush(engine);
            Tool = new EngineTool(engine.Kind);
        }
        else if (sel.Layer == Layer.Sound && _world.Sounds.TryGetValue(sel.At, out var sound))
        {
            SetBrush(sound);
            Tool = new SoundTool(sound.Sound);
        }
        else if (sel.Layer == Layer.Effect && _world.Effects.TryGetValue(sel.At, out var effect))
        {
            SetBrush(effect);
            Tool = new EffectTool();
        }
        else return;
        BrushOpen = true;
        Selected = null;
    }

    private List<Selection> ItemsAt(Hex cell)
    {
        var items = new List<Selection>();
        if (_world.Engines.ContainsKey(cell)) items.Add(new(cell, Layer.Engine));
        if (_world.Effects.ContainsKey(cell)) items.Add(new(cell, Layer.Effect));
        if (_world.Sounds.ContainsKey(cell)) items.Add(new(cell, Layer.Sound));
        return items;
    }

    /// <summary>Uses a tool on a cell. Returns what it placed, if it is one that does.</summary>
    private Selection? Apply(Tool tool, Hex cell)
    {
        switch (tool)
        {
            case EngineTool t:
                _world.SetEngine(cell, Brush(t.Kind));
                return new(cell, Layer.Engine);
            case SoundTool t:
                _world.SetSound(cell, Brush(t.Sound));
                return new(cell, Layer.Sound);
            case EffectTool:
                _world.SetEffect(cell, _effectBrush);
                return new(cell, Layer.Effect);
            case CellTool:
                _world.SetEnabled(cell, _enable ?? !_world.IsEnabled(cell));
                return null;
            default:
                _world.RemoveEngine(cell);
                _world.RemoveEffect(cell);
                _world.RemoveSound(cell);
                return null;
        }
    }

    /// <summary>Removes what the tool places, if it is on this cell. Returns whether anything went.</summary>
    private bool Remove(Tool tool, Hex cell) => tool switch
    {
        EngineTool t => _world.Engines.TryGetValue(cell, out var e) && e.Kind == t.Kind && _world.RemoveEngine(cell),
        SoundTool t => _world.Sounds.TryGetValue(cell, out var s) && s.Sound == t.Sound && _world.RemoveSound(cell),
        EffectTool => _world.RemoveEffect(cell),
        _ => false,
    };

    /// <summary>Moves the selected item, unless the cell already has something in its place.</summary>
    private bool MoveSelected(Hex to)
    {
        if (Selected is not { } sel) return false;
        if (sel.Layer != Layer.Sound && (Blocked = _world.Engines.ContainsKey(to) || _world.Effects.ContainsKey(to))) return false;
        if (sel.Layer == Layer.Engine)
        {
            if (!_world.Engines.ContainsKey(sel.At)) return false;
            _world.MoveEngine(sel.At, to);
        }
        else if (sel.Layer == Layer.Sound)
        {
            if (Blocked = _world.Sounds.ContainsKey(to)) return false;
            _world.MoveSound(sel.At, to);
        }
        else _world.MoveEffect(sel.At, to);
        Selected = sel with { At = to };
        Moving = true;
        return true;
    }
}
