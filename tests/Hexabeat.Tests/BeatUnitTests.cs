using Hexabeat.Core;
using Xunit;

namespace Hexabeat.Tests;

public class BeatUnitTests
{
    private readonly World _world = new(3);

    private static EngineTile Emitter(int unit, int every = 2, int offset = 0, int life = 2) =>
        new EngineTile(EngineKind.Emitter, HexDir.E, every, offset, life) with { BeatUnit = unit };

    [Theory]
    [InlineData(4, new[] { 4, 12, 20 }, new[] { 8, 16 })]
    [InlineData(8, new[] { 2, 6, 10, 14, 18, 22 }, new[] { 4, 8, 12, 16, 20 })]
    [InlineData(16, new[] { 1, 3, 5, 7, 9, 11, 13, 15, 17, 19, 21, 23 }, new[] { 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22 })]
    public void The_unit_sets_when_an_emitter_goes_off_and_how_fast_its_signals_move(int unit, int[] first, int[] second)
    {
        _world.SetEngine(new(0, 0), Emitter(unit, offset: 1));
        _world.SetSound(new(0, 0), new SoundTile(Sound.Tone));
        _world.SetSound(new(1, 0), new SoundTile(Sound.Tone));
        var hits = Enumerable.Range(0, 24).SelectMany(_ => { var f = _world.Advance(); return f.Hits.Select(h => (f.Step, h.At.Q)); }).ToList();
        Assert.Equal(first, hits.Where(h => h.Q == 0).Select(h => h.Step));
        Assert.Equal(second, hits.Where(h => h.Q == 1).Select(h => h.Step));
    }

    [Fact]
    public void A_signal_does_what_its_cell_does_only_as_it_lands()
    {
        _world.SetEngine(new(0, 0), Emitter(4, every: 32));
        _world.SetEngine(new(1, 0), new EngineTile(EngineKind.Cup) with { Fill = 30, Decay = 0 });
        for (int i = 0; i < 8; i++) _world.Advance();
        Assert.Equal(30, _world.LevelOf(new(1, 0)));
    }

    [Fact]
    public void A_slow_signal_stays_a_whole_beat_on_the_cell_it_dies_on()
    {
        _world.SetEngine(new(0, 0), Emitter(4, every: 32, life: 1));
        Assert.Equal(new[] { 0, 0, 0, 0, 1, 1, 1, 1 }, Enumerable.Range(0, 8).Select(_ => Assert.Single(_world.Advance().Pulses).At.Q));
        Assert.Empty(_world.Advance().Pulses);
    }

    [Fact]
    public void Signals_at_different_speeds_pass_through_each_other()
    {
        _world.SetEngine(new(0, 0), Emitter(4, every: 32));
        _world.SetEngine(new(-1, 0), Emitter(16, every: 32, life: 5));
        for (int i = 0; i < 3; i++) Assert.Equal(2, _world.Advance().Pulses.Count);
    }

    [Theory]
    [InlineData(4, 8, 6, 5)]
    [InlineData(8, 4, 3, 10)]
    [InlineData(16, 2, 2, 20)]
    public void An_older_save_keeps_its_timing(int unit, int length, int rest, int decay)
    {
        GridSave.Read(_world, """{"Engines":[{"Q":0,"R":0,"Kind":"Emitter","Ways":[{"Dir":"E"}],"Every":6,"Offset":5},{"Q":1,"R":0,"Kind":"Kill","Ways":[{"Dir":"E"}],"Rest":3},{"Q":2,"R":0,"Kind":"Cup","Ways":[{"Dir":"E"}],"Decay":10}],"Sounds":[{"Q":0,"R":0,"Sound":"tone","Beats":4}]}""", unit);
        void Check(World world)
        {
            var emitter = world.Engines[new(0, 0)];
            Assert.Equal((unit, 6, 5), (emitter.BeatUnit, emitter.Every, emitter.Offset));
            Assert.Equal((length, rest, decay), (world.Sounds[new(0, 0)].Length, world.Engines[new(1, 0)].Rest, world.Engines[new(2, 0)].Decay));
        }
        Check(_world);
        // Saved again, it no longer matters what the old setting was.
        var back = new World(3);
        GridSave.Read(back, GridSave.Write(_world), 16);
        Check(back);
    }
}
