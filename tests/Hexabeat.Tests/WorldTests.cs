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
        for (int turns = 0; turns <= (int)dir; turns++) world.PlaceEngine(new Hex(0, 0), EngineKind.Emitter);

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
        world.PlaceEngine(new Hex(0, 0), EngineKind.Emitter);
        world.PlaceSound(new Hex(2, 0), Sound.Sine);

        var hits = Enumerable.Range(0, World.EmitterInterval + 3).Select(_ => world.Advance())
            .Where(f => f.Hits.Count > 0).Select(f => f.Step);
        Assert.Equal(new[] { 2, World.EmitterInterval + 2 }, hits);
    }

    [Fact]
    public void A_cell_holds_an_engine_and_a_sound_and_each_is_removed_alone()
    {
        var world = new World(3);
        var cell = new Hex(0, 0);
        world.PlaceEngine(cell, EngineKind.Emitter);
        world.PlaceSound(cell, Sound.Sine);
        Assert.Equal(cell, Assert.Single(world.Advance().Hits).At);

        world.RemoveEngine(cell);
        Assert.Empty(world.Engines);
        Assert.Single(world.Sounds);
    }

    [Fact]
    public void Two_pulses_landing_on_one_cell_set_its_sound_off_once()
    {
        var world = new World(3);
        world.PlaceEngine(new Hex(-1, 0), EngineKind.Emitter);
        world.PlaceEngine(new Hex(1, 0), EngineKind.Emitter);
        for (int i = 0; i < 3; i++) world.PlaceEngine(new Hex(1, 0), EngineKind.Emitter);
        world.PlaceSound(new Hex(0, 0), Sound.Sine);

        world.Advance();
        var frame = world.Advance();
        Assert.Equal(2, frame.Pulses.Count);
        Assert.Single(frame.Hits);
    }
}
