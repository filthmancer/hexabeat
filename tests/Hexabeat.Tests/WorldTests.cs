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
    public void A_pulse_steps_one_way_until_it_leaves_the_grid(HexDir dir)
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, dir));

        var expected = new Hex(0, 0);
        for (int step = 0; step <= 3; step++)
        {
            Assert.Equal(expected, Assert.Single(world.Advance().Pulses).At);
            expected = expected.Step(dir);
        }
        Assert.Empty(world.Advance().Pulses);
    }

    [Fact]
    public void A_pulse_sets_off_a_sound_on_the_step_it_lands()
    {
        var world = new World(3);
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter));
        world.SetSound(new Hex(2, 0), new SoundTile(Sound.Sine));

        var hits = Enumerable.Range(0, EngineTile.DefaultEvery + 3).Select(_ => world.Advance())
            .Where(f => f.Hits.Count > 0).Select(f => f.Step);
        Assert.Equal(new[] { 2, EngineTile.DefaultEvery + 2 }, hits);
    }

    [Fact]
    public void A_cell_holds_an_engine_and_a_sound_and_each_is_removed_alone()
    {
        var world = new World(3);
        var cell = new Hex(0, 0);
        world.SetEngine(cell, new EngineTile(EngineKind.Emitter));
        world.SetSound(cell, new SoundTile(Sound.Sine));
        Assert.Equal(cell, Assert.Single(world.Advance().Hits).At);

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
        world.SetSound(new Hex(0, 0), new SoundTile(Sound.Sine));

        world.Advance();
        var frame = world.Advance();
        Assert.Equal(2, frame.Pulses.Count);
        Assert.Single(frame.Hits);
    }

    [Fact]
    public void An_emitter_goes_off_on_the_beats_it_is_set_to()
    {
        var world = new World(0);
        // Every 2 beats from beat 2: the backbeat.
        world.SetEngine(new Hex(0, 0), new EngineTile(EngineKind.Emitter, Every: 4, Offset: 2));
        var steps = Enumerable.Range(0, 12).Select(_ => world.Advance()).Where(f => f.Pulses.Count > 0).Select(f => f.Step);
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
    public void Pitch_is_in_semitones(int pitch, double frequency, string note)
    {
        var tile = new SoundTile(Sound.Sine, pitch);
        Assert.Equal(frequency, tile.Frequency, 2);
        Assert.Equal(note, tile.Note);
    }
}
