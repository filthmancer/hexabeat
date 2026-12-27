using Hexabeat.Core;
using Xunit;

namespace Hexabeat.Tests;

public class EditorTests
{
    private static readonly Hex A = new(0, 0), B = new(1, 0), C = new(2, 0);
    private static readonly Tool Tone = new SoundTool(Sound.Tone), Emitter = new EngineTool(EngineKind.Emitter);
    private readonly World _world = new(3);
    private readonly Editor _editor;

    public EditorTests() => _editor = new(_world);

    private void Stroke(params Hex[] cells)
    {
        _editor.Press(cells[0]);
        foreach (var cell in cells.Skip(1)) _editor.Drag(cell);
        _editor.Release();
    }

    [Fact]
    public void A_tool_places_one_item_and_goes_back_to_selecting_with_it_selected()
    {
        _editor.Pick(Tone);
        Stroke(A, B, C);
        Assert.Equal(A, Assert.Single(_world.Sounds).Key);
        Assert.Null(_editor.Tool);
        Assert.Equal(new Selection(A, Layer.Sound), _editor.Selected);

        _editor.Pick(Emitter);
        _editor.Drop(Tone, B);
        Assert.Null(_editor.Tool);
    }

    [Fact]
    public void The_cell_tool_switches_every_cell_the_way_of_the_first_and_stays_in_hand()
    {
        _world.SetEnabled(B, false);
        _editor.Pick(new CellTool());
        Stroke(A, B, C);
        Assert.DoesNotContain(new[] { A, B, C }, _world.IsEnabled);
        Assert.Equal(new CellTool(), _editor.Tool);
        Stroke(B, C);
        Assert.Equal(new[] { false, true, true }, new[] { A, B, C }.Select(_world.IsEnabled));

        _editor.Escape();
        Assert.Null(_editor.Tool);
        _editor.Drop(new CellTool(), A);
        Assert.True(_world.IsEnabled(A));
    }

    [Fact]
    public void Using_a_tool_on_its_own_item_removes_it()
    {
        _editor.Drop(Tone, A);
        _editor.Pick(Tone);
        Stroke(A);
        Assert.Empty(_world.Sounds);
        Assert.Null(_editor.Tool);
        Assert.Null(_editor.Selected);
    }

    [Fact]
    public void Dragging_from_a_new_emitter_aims_it()
    {
        _editor.Pick(Emitter);
        Stroke(A, new Hex(-1, 0), new Hex(-2, 1));
        Assert.Equal(HexDir.W, Assert.Single(_world.Engines).Value.Dir);
        _editor.Pick(Emitter);
        Stroke(B, new Hex(1, 5));
        Assert.Equal(HexDir.SE, _world.Engines[B].Dir);
    }

    [Fact]
    public void With_no_tool_a_tap_selects_and_another_goes_on_to_the_next_item()
    {
        _editor.Drop(Tone, A);
        _editor.Drop(Emitter, A);
        Stroke(B);
        Assert.Null(_editor.Selected);
        Stroke(A);
        Assert.Equal(Layer.Engine, _editor.Selected?.Layer);
        Stroke(A);
        Assert.Equal(Layer.Sound, _editor.Selected?.Layer);
    }

    [Fact]
    public void Dragging_the_selection_moves_only_it_and_never_onto_its_own_kind()
    {
        _editor.SetBrush(new SoundTile(Sound.Tone, 7));
        _editor.Drop(Tone, A);
        _editor.Drop(Emitter, C);
        _editor.Drop(Emitter, A);
        Stroke(A, B, C);
        Assert.True(_editor.Blocked);
        Assert.Equal(new[] { B, C }, _world.Engines.Keys.OrderBy(h => h.Q));
        Assert.Equal(new Selection(B, Layer.Engine), _editor.Selected);
        Assert.Equal(7, _world.Sounds[A].Pitch);
    }

    [Fact]
    public void Dragging_a_direction_node_leaves_the_ones_it_passes_and_a_tap_on_it_selects_what_is_under()
    {
        _editor.Drop(Tone, B);
        _world.SetEngine(A, new EngineTile(EngineKind.Arrow, new Way[] { new(HexDir.E, 5), new(HexDir.SE, 2) }));
        Stroke(A);
        _editor.Press(B, HexDir.E);
        _editor.Drag(new Hex(0, 1));
        _editor.Drag(new Hex(-1, 1));
        _editor.Release();
        Assert.Equal(new Way[] { new(HexDir.SW, 5), new(HexDir.SE, 2) }, _world.Engines[A].Ways);
        Assert.Equal(A, _editor.Selected?.At);

        _editor.Press(B, HexDir.E);
        _editor.Release();
        Assert.Equal(new Selection(B, Layer.Sound), _editor.Selected);
    }

    [Fact]
    public void Copying_takes_up_the_tool_with_the_same_settings()
    {
        _editor.Drop(Tone, A);
        _world.SetSound(A, new SoundTile(Sound.Tone, -5));
        _editor.CopySelected();
        Stroke(B);
        Assert.Equal(-5, _world.Sounds[B].Pitch);
    }

    [Fact]
    public void Clearing_takes_everything_but_the_disabled_cells()
    {
        var world = new World(3);
        var editor = new Editor(world);
        Hex emitter = new(0, 0), sound = new(1, 0), effect = new(0, 1), off = new(2, 0);
        world.SetEngine(emitter, new EngineTile(EngineKind.Emitter, HexDir.E));
        world.SetSound(sound, new SoundTile(Sound.Tone));
        world.SetEffect(effect, new EffectTile());
        world.SetLinked(effect, sound, true);
        world.SetEnabled(off, false);
        world.Advance();
        editor.Press(sound);

        editor.Clear();

        Assert.True(world.IsEmpty);
        Assert.Empty(world.Links);
        Assert.Null(editor.Selected);
        Assert.False(world.IsEnabled(off));
        Assert.Empty(world.Advance().Pulses);
    }

    [Fact]
    public void The_trash_deletes_the_selection_or_else_clears_cells()
    {
        _editor.Drop(Tone, A);
        _editor.Drop(Emitter, A);
        _editor.Drop(Emitter, B);
        _editor.Pick(new TrashTool());
        Assert.Equal(A, Assert.Single(_world.Engines).Key);
        Assert.Null(_editor.Tool);

        _editor.Drop(Emitter, C);
        Stroke(B);
        _editor.Pick(new TrashTool());
        Stroke(A, B, C);
        Assert.Equal(new TrashTool(), _editor.Tool);
        Assert.Empty(_world.Engines);
        Assert.Empty(_world.Sounds);
    }

    [Fact]
    public void Picking_the_held_tool_puts_it_down()
    {
        foreach (var tool in new[] { Tone, Emitter, new TrashTool() })
        {
            _editor.Pick(tool);
            Assert.Equal(tool, _editor.Tool);
            _editor.Pick(tool);
            Assert.Null(_editor.Tool);
        }
    }

    [Fact]
    public void A_pitch_drag_sets_the_pressed_sound_within_its_range()
    {
        _editor.Pick(Tone);
        _editor.Press(A);
        Assert.Equal(5, _editor.DragPitch(5)?.Pitch);
        Assert.Null(_editor.DragPitch(5));
        Assert.Equal(24, _editor.DragPitch(40)?.Pitch);
        _editor.Release();
        Assert.Null(_editor.DragPitch(0));
        // What the tool places next is unchanged.
        Assert.Equal(0, _editor.Brush(Sound.Tone).Pitch);

        // Pressing it with the tool removes it, so there is nothing to set.
        _editor.Pick(Tone);
        _editor.Press(A);
        Assert.Null(_editor.PressedSound);
    }

    [Fact]
    public void A_pitch_drag_keeps_the_selection_where_there_is_an_engine_too()
    {
        _editor.Drop(Emitter, A);
        _editor.Drop(Tone, A);
        _editor.Press(A);
        _editor.DragPitch(-3);
        _editor.Release();
        Assert.Equal(new Selection(A, Layer.Sound), _editor.Selected);
        Assert.Equal(-3, _world.Sounds[A].Pitch);
    }
}
