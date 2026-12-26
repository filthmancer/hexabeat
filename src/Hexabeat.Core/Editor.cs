namespace Hexabeat.Core;

/// <summary>What pressing the board does while it is held. With no tool held, pressing selects.</summary>
public abstract record Tool;
public sealed record EngineTool(EngineKind Kind) : Tool;
public sealed record SoundTool(Sound Sound) : Tool;
/// <summary>Clears whole cells.</summary>
public sealed record TrashTool : Tool;

/// <summary>The two things a cell can hold.</summary>
public enum Layer { Engine, Sound }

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

    private bool _pressed;
    /// <summary>The last cell the press in progress was over, so each is dealt with once.</summary>
    private Hex? _last;
    /// <summary>The press used up the held tool, which is put down when it is let go. Not the trash, which stays.</summary>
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
    public Selection? Selected { get; private set; }
    /// <summary>Whether the held tool's settings show under its name. They do each time one is picked.</summary>
    public bool BrushOpen { get; set; }
    /// <summary>Whether a selected item's settings show under its name. One setting for every item.</summary>
    public bool SettingsOpen { get; set; }
    /// <summary>The selection is being dragged.</summary>
    public bool Moving { get; private set; }

    /// <summary>The sound this press selected or placed, whose pitch a drag up or down can set.</summary>
    public Hex? PressedSound { get; private set; }

    /// <summary>The selection was last dragged to a cell that already holds one of its layer, so it stayed behind.</summary>
    public bool Blocked { get; private set; }

    /// <summary>The engine item whose directions show as nodes: the selected one, or the one being aimed as it is placed.</summary>
    public Hex? Directed => _aim?.At ?? (Tool is null && Selected is { Layer: Layer.Engine } s ? s.At : null);

    /// <summary>What a tool places, with the settings new ones get.</summary>
    public EngineTile Brush(EngineKind kind) => _engineBrushes[kind];
    public SoundTile Brush(Sound sound) => _soundBrushes[sound];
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
        else { Tool = tool; BrushOpen = true; Selected = null; }
    }

    public void PutDown() => Tool = null;

    /// <summary>Closes one thing: the held tool's settings, the selection's settings, then the tool or the selection.</summary>
    public void Escape()
    {
        if (Tool is not null and not TrashTool && BrushOpen) BrushOpen = false;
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
        _used = tool is not TrashTool;
        if (!Remove(tool, at))
        {
            _placed = Apply(tool, at);
            if (tool is EngineTool t) _aim = (at, Brush(t.Kind), Brush(t.Kind).Dir, Brush(t.Kind).Dir);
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
        // Items go down one to a press. Only the trash goes on over other cells.
        if (Tool is not TrashTool) return false;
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
            Selected = _placed;
        }
        _placed = null;
        _pressed = _used = _cycle = Moving = false;
        _last = _under = PressedSound = null;
        _aim = null;
    }

    /// <summary>A tool dragged from its panel onto a cell. The new item is selected.</summary>
    public void Drop(Tool tool, Hex cell)
    {
        if (!_world.Contains(cell)) return;
        if (tool is not TrashTool) PutDown();
        Selected = Apply(tool, cell);
    }

    public void DeleteSelected()
    {
        if (Selected is not { } sel) return;
        if (sel.Layer == Layer.Engine) _world.RemoveEngine(sel.At);
        else _world.RemoveSound(sel.At);
        Selected = null;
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
        else return;
        BrushOpen = true;
        Selected = null;
    }

    private List<Selection> ItemsAt(Hex cell)
    {
        var items = new List<Selection>();
        if (_world.Engines.ContainsKey(cell)) items.Add(new(cell, Layer.Engine));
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
            default:
                _world.RemoveEngine(cell);
                _world.RemoveSound(cell);
                return null;
        }
    }

    /// <summary>Removes what the tool places, if it is on this cell. Returns whether anything went.</summary>
    private bool Remove(Tool tool, Hex cell) => tool switch
    {
        EngineTool t => _world.Engines.TryGetValue(cell, out var e) && e.Kind == t.Kind && _world.RemoveEngine(cell),
        SoundTool t => _world.Sounds.TryGetValue(cell, out var s) && s.Sound == t.Sound && _world.RemoveSound(cell),
        _ => false,
    };

    /// <summary>Moves the selected item, unless the cell already holds one of its layer.</summary>
    private bool MoveSelected(Hex to)
    {
        if (Selected is not { } sel) return false;
        if (sel.Layer == Layer.Engine)
        {
            if (Blocked = _world.Engines.ContainsKey(to)) return false;
            if (!_world.Engines.TryGetValue(sel.At, out var tile)) return false;
            _world.RemoveEngine(sel.At);
            _world.SetEngine(to, tile);
        }
        else
        {
            if (Blocked = _world.Sounds.ContainsKey(to)) return false;
            if (!_world.Sounds.TryGetValue(sel.At, out var tile)) return false;
            _world.RemoveSound(sel.At);
            _world.SetSound(to, tile);
        }
        Selected = sel with { At = to };
        Moving = true;
        return true;
    }
}
