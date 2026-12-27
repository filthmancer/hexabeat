using Hexabeat.Core;
using Xunit;

namespace Hexabeat.Tests;

public class WorldTests
{
    [Theory]
    [InlineData(HexDir.E)]
    [InlineData(HexDir.SE)]
    [InlineData(HexDir.SW)]
    [InlineData(HexDir.W)]
    [InlineData(HexDir.NW)]
    [InlineData(HexDir.NE)]
    public void A_pulse_steps_one_way_and_turns_back_at_the_side(HexDir dir)
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, dir));

        var expected = new Hex(0, 0);
        for (int step = 0; step <= 3; step++)
        {
            Assert.Equal(expected, Assert.Single(world.AdvanceBeat().Pulses).At);
            expected = expected.Step(dir);
        }
        Assert.Equal(new Hex(0, 0).Step(dir).Step(dir), Assert.Single(world.AdvanceBeat().Pulses).At);
    }

    [Fact]
    public void Extra_rows_fill_out_the_grid_with_disabled_cells()
    {
        var world = new World(4, extraRows: 3);
        Assert.Equal(new[] { 8, 9, 8, 9, 8, 9, 8, 9, 8, 9, 8, 9, 8, 9, 8 }, world.Cells.GroupBy(c => c.R).Select(row => row.Count()));
        Assert.Equal(new World(4).Cells, world.Cells.Where(world.IsEnabled));
    }

    [Fact]
    public void A_pulse_turns_back_at_a_disabled_cell()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter));
        world.SetEnabled(new Hex(2, 0), false);
        var path = Enumerable.Range(0, 4).Select(_ => Assert.Single(world.AdvanceBeat().Pulses).At.Q);
        Assert.Equal(new[] { 0, 1, 0, -1 }, path);
    }

    [Fact]
    public void A_pulse_shut_in_on_both_sides_stays_until_let_out()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter));
        world.SetEnabled(new Hex(1, 0), false);
        world.SetEnabled(new Hex(-1, 0), false);
        for (int i = 0; i < 4; i++) Assert.Equal(new Hex(0, 0), Assert.Single(world.AdvanceBeat().Pulses).At);
        world.SetEnabled(new Hex(1, 0), true);
        Assert.Equal(new Hex(1, 0), Assert.Single(world.AdvanceBeat().Pulses).At);
    }

    [Fact]
    public void Disabling_a_cell_stops_its_emitter_and_the_pulse_on_it_but_keeps_its_items()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, Every: 1));
        world.AdvanceBeat();
        world.SetEnabled(new Hex(0, 0), false);
        Assert.Empty(world.AdvanceBeat().Pulses);
        Assert.Single(world.Engines);
        world.SetEnabled(new Hex(0, 0), true);
        Assert.Single(world.AdvanceBeat().Pulses);
    }

    [Fact]
    public void Pulses_do_not_pile_up()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, Every: 1, Life: EngineTile.MaxLife));
        world.SetEngine(new Hex(2, 0), new EngineTile(EngineKind.Arrow, Enum.GetValues<HexDir>().Select(d => new Way(d)).ToArray()));
        for (int i = 0; i < 2000; i++) Assert.True(world.AdvanceBeat().Pulses.Count <= 6 * world.Cells.Count);
    }

    [Fact]
    public void A_pulse_dies_after_the_steps_its_emitter_gives_it()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, Life: 5));
        // The step it is sent, then five more: out to the side and two back.
        for (int i = 0; i < 5; i++) world.AdvanceBeat();
        Assert.Equal(new Hex(1, 0), Assert.Single(world.AdvanceBeat().Pulses).At);
        Assert.Empty(world.AdvanceBeat().Pulses);
    }

    [Fact]
    public void An_arrow_sends_a_pulse_its_way_on_the_next_step()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter));
        world.SetEngine(new Hex(1, 0), new EngineTile(EngineKind.Arrow, HexDir.SW));
        var path = Enumerable.Range(0, 4).Select(_ => Assert.Single(world.AdvanceBeat().Pulses).At);
        Assert.Equal(new Hex[] { new(0, 0), new(1, 0), new(0, 1), new(-1, 2) }, path);
    }

    [Fact]
    public void An_arrow_chooses_by_weight()
    {
        var tile = new EngineTile(EngineKind.Arrow).WithWay().WithWeight(HexDir.E, 3);
        var random = new Random(1);
        int east = Enumerable.Range(0, 4000).Count(_ => tile.Choose(random) == HexDir.E);
        Assert.InRange(east, 2850, 3150);
    }

    [Fact]
    public void A_sequential_arrow_takes_its_ways_in_order_and_keeps_its_place_when_edited()
    {
        var world = new World(3);
        var arrow = new Hex(1, 0);
        var tile = new EngineTile(EngineKind.Arrow, new Way[] { new(HexDir.NE), new(HexDir.SW, 9), new(HexDir.E) }, Sequential: true);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, Every: 4, Life: 2));
        world.SetEngine(arrow, tile);
        HexDir Next()
        {
            HexDir? dir = null;
            for (int i = 0; i < 4; i++) dir = world.AdvanceBeat().Pulses.FirstOrDefault(p => p.At == arrow)?.Dir ?? dir;
            return dir!.Value;
        }

        Assert.Equal(new[] { HexDir.NE, HexDir.SW, HexDir.E, HexDir.NE }, Enumerable.Range(0, 4).Select(_ => Next()));
        world.SetEngine(arrow, tile.Aimed(HexDir.SW, HexDir.W));
        Assert.Equal(HexDir.W, Next());
        world.SetEngine(arrow, tile with { Sequential = false });
        world.SetEngine(arrow, tile);
        Assert.Equal(HexDir.NE, Next());
    }

    [Fact]
    public void An_arrow_has_one_to_six_directions_all_different()
    {
        var tile = new EngineTile(EngineKind.Arrow, HexDir.NW);
        Assert.Same(tile, tile.WithoutWay(HexDir.NW));
        for (int i = 0; i < 8; i++) tile = tile.WithWay();
        Assert.Equal(6, tile.Ways.Select(w => w.Dir).Distinct().Count());
        Assert.Equal(6, tile.Ways.Count);
    }

    [Fact]
    public void A_pulse_sets_off_a_sound_on_the_step_it_lands()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter));
        world.SetSound(new Hex(2, 0), new SoundTile(Sound.Tone));

        var hits = Enumerable.Range(0, EngineTile.DefaultEvery + 3).Select(_ => world.AdvanceBeat())
            .Where(f => f.Hits.Count > 0).Select(f => f.Step);
        // There, back from the side, and the next pulse.
        Assert.Equal(new[] { 2, 4, EngineTile.DefaultEvery + 2 }, hits);
    }

    [Fact]
    public void A_cell_holds_an_engine_and_a_sound_and_each_is_removed_alone()
    {
        var world = new World(3);
        var cell = new Hex(0, 0);
        world.SetEngine(cell, new EngineTile(EngineKind.Emitter));
        world.SetSound(cell, new SoundTile(Sound.Tone));
        Assert.Equal(cell, Assert.Single(world.AdvanceBeat().Hits).At);

        world.RemoveEngine(cell);
        Assert.Empty(world.Engines);
        Assert.Single(world.Sounds);
    }

    [Fact]
    public void Two_pulses_landing_on_one_cell_set_its_sound_off_once()
    {
        var world = new World(3);
        world.SetEngine(new Hex(-1, 0), new EngineTile(EngineKind.Emitter));
        world.SetEngine(new Hex(1, 0), new EngineTile(EngineKind.Emitter, HexDir.W));
        world.SetSound(new Hex(0, 0), new SoundTile(Sound.Tone));

        world.AdvanceBeat();
        var frame = world.AdvanceBeat();
        Assert.Equal(2, frame.Pulses.Count);
        Assert.Single(frame.Hits);
    }

    [Fact]
    public void An_emitter_goes_off_on_the_beats_it_is_set_to()
    {
        var world = new World(3);
        // Every 4 beats from beat 3: the backbeat, in eighths.
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, Every: 4, Offset: 2, Life: 1));
        world.SetSound(new Hex(0, 0), new SoundTile(Sound.Tone));
        var steps = Enumerable.Range(0, 12).Select(_ => world.AdvanceBeat()).Where(f => f.Hits.Count > 0).Select(f => f.Step);
        Assert.Equal(new[] { 2, 6, 10 }, steps);
    }

    [Fact]
    public void Shortening_the_round_keeps_the_offset_inside_it()
    {
        Assert.Equal(2, new EngineTile(EngineKind.Emitter, Every: 8, Offset: 7).WithEvery(3).Offset);
    }

    [Theory]
    [InlineData(-12, 220, "A3")]
    [InlineData(0, 440, "A4")]
    [InlineData(3, 523.25, "C5")]
    [InlineData(12, 880, "A5")]
    [InlineData(-24, 110, "A2")]
    [InlineData(24, 1760, "A6")]
    public void Pitch_is_in_semitones(int pitch, double frequency, string note)
    {
        var tile = new SoundTile(Sound.Tone, pitch);
        Assert.Equal(frequency, tile.Frequency, 2);
        Assert.Equal(note, tile.Note);
    }

    /// <summary>The steps, of the first few, on which a signal gets past a kill two cells from an emitter that goes off every beat.</summary>
    private static List<int> StepsPast(int rest, int steps)
    {
        var world = new World(4);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, Every: 1, Life: 3));
        world.SetEngine(new Hex(2, 0), new EngineTile(EngineKind.Kill) with { Rest = rest });
        return Enumerable.Range(0, steps).Where(_ => world.AdvanceBeat().Pulses.Any(p => p.At == new Hex(3, 0))).ToList();
    }

    [Fact]
    public void A_kill_with_no_rest_lets_nothing_past() => Assert.Empty(StepsPast(0, 40));

    [Fact]
    public void A_kill_lets_signals_pass_for_its_rest_and_then_kills_again()
    {
        // It kills on steps 2, 5 and 8, so what lands on the two steps after each is past it one step later.
        Assert.Equal(new[] { 4, 5, 7, 8, 10 }, StepsPast(2, 11));
        // The longest: it kills on step 2 and next on 35.
        Assert.Equal(Enumerable.Range(4, 32), StepsPast(EngineTile.MaxRest, 37));
    }

    [Fact]
    public void A_killed_signal_still_plays_the_sound_where_it_lands()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter));
        world.SetEngine(new Hex(1, 0), new EngineTile(EngineKind.Kill));
        world.SetSound(new Hex(1, 0), new SoundTile(Sound.Tone));
        world.AdvanceBeat();
        Assert.Equal(new Hex(1, 0), Assert.Single(world.AdvanceBeat().Hits).At);
        var after = world.AdvanceBeat();
        Assert.Empty(after.Pulses);
        Assert.Empty(after.Hits);
    }

    [Fact]
    public void Signals_that_land_on_a_kill_together_all_die()
    {
        var world = new World(3);
        world.SetEngine(new Hex(-1, 0), new EngineTile(EngineKind.Emitter));
        world.SetEngine(new Hex(1, 0), new EngineTile(EngineKind.Emitter, HexDir.W));
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Kill) with { Rest = 4 });
        world.AdvanceBeat();
        Assert.Equal(2, world.AdvanceBeat().Pulses.Count);
        Assert.Empty(world.AdvanceBeat().Pulses);
    }
}
