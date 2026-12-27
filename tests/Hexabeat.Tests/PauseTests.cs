using Hexabeat.Core;
using Xunit;

namespace Hexabeat.Tests;

public class PauseTests
{
    private static readonly Hex Source = new(-1, 0), Pause = new(0, 0), Next = new(1, 0), Filler = new(-1, 1), Cup = new(0, 1);
    private readonly World _world = new(3);

    private static EngineTile Tile(int from, int to) => new EngineTile(EngineKind.Pause) with { HoldMin = from, HoldMax = to };

    /// <summary>The beats that a signal lands on the cell after the pause.</summary>
    private int[] Arrivals(int beats) => Enumerable.Range(0, beats)
        .Where(_ => { var f = _world.AdvanceBeat(); return f.Pulses.Any(p => p.At == Next && p.Landed == f.Step * World.StepsPerBeat); }).ToArray();

    /// <summary>A signal lands on the pause every so many beats, from beat 1, and on a cup that one signal fills every so many, from the beat given.</summary>
    private void SetCup(int every, int cupEvery, int cupFrom)
    {
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter, HexDir.E, every, Life: 3));
        _world.SetEngine(Pause, Tile(0, 0));
        _world.SetEngine(Filler, new EngineTile(EngineKind.Emitter, HexDir.E, cupEvery, cupFrom - 1, Life: 1));
        _world.SetEngine(Cup, new EngineTile(EngineKind.Cup) with { Fill = 100 });
        Assert.True(_world.SetPouring(Cup, Pause, true));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 3)]
    [InlineData(5, 7)]
    public void A_signal_is_held_for_that_many_steps_more(int hold, int arrives)
    {
        // Two steps of life are just enough, so holding uses none.
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter, HexDir.E, 32, Life: 2));
        _world.SetEngine(Pause, Tile(hold, hold));
        Assert.Equal(new[] { arrives }, Arrivals(20));
    }

    [Fact]
    public void The_steps_are_the_signals_own()
    {
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter, HexDir.E, 32, Life: 2) with { BeatUnit = 4 });
        _world.SetEngine(Pause, Tile(3, 3));
        Assert.Equal(new[] { 10 }, Arrivals(20));
    }

    [Fact]
    public void A_range_holds_each_signal_for_a_random_time_within_it()
    {
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter, HexDir.E, 10, Life: 2));
        _world.SetEngine(Pause, Tile(2, 5));
        var holds = Arrivals(2000).Select(b => b % 10 - 2).ToArray();
        Assert.Equal(200, holds.Length);
        Assert.Equal(new[] { 2, 3, 4, 5 }, holds.Distinct().Order());
    }

    [Fact]
    public void A_sound_on_a_pause_plays_once_for_each_signal()
    {
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter, HexDir.E, 8, Life: 1));
        _world.SetEngine(Pause, Tile(4, 4));
        _world.SetSound(Pause, new SoundTile(Sound.Tone));
        Assert.Single(Enumerable.Range(0, 8).SelectMany(_ => _world.AdvanceBeat().Hits));
    }

    [Fact]
    public void A_linked_cup_lets_signals_go_when_it_is_full()
    {
        SetCup(32, 12, 8);
        // The cup is full on beat 8, counted from 0, and a signal takes a beat to step off, as an emitter's does.
        Assert.Equal(new[] { 9 }, Arrivals(30));
    }

    [Fact]
    public void Signals_waiting_do_not_pile_up_but_each_plays_its_sound()
    {
        SetCup(1, 32, 32);
        _world.SetSound(Pause, new SoundTile(Sound.Tone));
        var frames = Enumerable.Range(0, 20).Select(_ => _world.AdvanceBeat()).ToList();
        Assert.Equal(19, frames.Sum(f => f.Hits.Count));
        Assert.Single(frames[^1].Pulses, p => p.At == Pause);
        Assert.Equal(new[] { 13 }, Arrivals(20));
    }

    [Fact]
    public void One_that_lands_as_the_cup_fills_goes_straight_on()
    {
        SetCup(8, 8, 1);
        Assert.Equal(new[] { 2, 10 }, Arrivals(16));
    }

    [Theory]
    [InlineData("unlink")]
    [InlineData("delete the cup")]
    [InlineData("delete the pause")]
    [InlineData("move the pause")]
    public void Signals_go_on_once_nothing_holds_them(string how)
    {
        SetCup(32, 32, 32);
        Assert.Empty(Arrivals(10));
        if (how == "unlink") _world.SetPouring(Cup, Pause, false);
        else if (how == "delete the cup") _world.RemoveEngine(Cup);
        else if (how == "delete the pause") _world.RemoveEngine(Pause);
        else _world.MoveEngine(Pause, new(0, -1));
        Assert.Equal(new[] { 0 }, Arrivals(10));
    }

    [Fact]
    public void Its_range_and_its_link_are_saved()
    {
        SetCup(8, 8, 1);
        _world.SetEngine(Pause, Tile(3, 9));
        var back = new World(3);
        GridSave.Read(back, GridSave.Write(_world), 8);
        Assert.Equal((3, 9), (back.Engines[Pause].HoldMin, back.Engines[Pause].HoldMax));
        Assert.Equal((Cup, Pause), Assert.Single(back.Pours));
    }

    [Fact]
    public void The_ends_of_the_range_never_cross()
    {
        Assert.Equal((6, 6), (Tile(2, 4).WithHoldMin(6).HoldMin, Tile(2, 4).WithHoldMin(6).HoldMax));
        Assert.Equal((1, 1), (Tile(2, 4).WithHoldMax(1).HoldMin, Tile(2, 4).WithHoldMax(1).HoldMax));
    }
}
