using Hexabeat.Core;
using Xunit;

namespace Hexabeat.Tests;

public class CupTests
{
    private static readonly Hex Source = new(0, 0), Cup = new(1, 0), Other = new(-1, 1), Free = new(0, -1);
    private readonly World _world = new(3);

    /// <summary>A signal lands on the cup every so many steps, from step 1.</summary>
    private void Set(int every, EngineTile cup)
    {
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter, HexDir.E, every, Life: 1));
        _world.SetEngine(Cup, cup);
    }

    private static EngineTile Tile(int fill, int decay, bool staysFull = false) =>
        new EngineTile(EngineKind.Cup) with { Fill = fill, Decay = decay, StaysFull = staysFull };

    private CupBeat[] Run(int steps) => Enumerable.Range(0, steps).Select(_ => _world.AdvanceBeat().Cups[Cup]).ToArray();

    [Fact]
    public void A_cup_fills_by_each_signal_and_drains_each_beat_but_not_below_empty()
    {
        Set(4, Tile(30, 20));
        Assert.Equal(new CupBeat[] { new(0, 0), new(30, 10), new(10, 0), new(0, 0), new(0, 0), new(30, 10) }, Run(6));
    }

    [Theory]
    [InlineData(false, new[] { 0, 50, 100, 50, 100 })]
    [InlineData(true, new[] { 0, 50, 90, 100, 100 })]
    public void A_full_cup_empties_or_stays_full(bool staysFull, int[] levels)
    {
        Set(1, Tile(50, staysFull ? 10 : 0, staysFull));
        Assert.Equal(levels.Select(l => (double)l), Run(5).Select(b => b.Level));
    }

    [Fact]
    public void A_linked_emitter_goes_off_when_the_cup_is_full_and_not_on_its_beats()
    {
        Set(1, Tile(50, 0));
        _world.SetEngine(Other, new EngineTile(EngineKind.Emitter, HexDir.W, 1));
        _world.SetPouring(Cup, Other, true);
        Assert.Equal(new[] { false, false, true, false, true }, Enumerable.Range(0, 5).Select(_ => _world.AdvanceBeat().Pulses.Any(p => p.At == Other)));
        _world.SetPouring(Cup, Other, false);
        Assert.Contains(_world.AdvanceBeat().Pulses, p => p.At == Other);
    }

    [Fact]
    public void A_cup_lowers_an_envelope_and_moves_a_filter()
    {
        Set(1, Tile(50, 0));
        _world.SetSound(Source, new SoundTile(Sound.Tone));
        _world.SetEffect(Other, new EffectTile { Envelope = new Envelope(Empty: 4) });
        _world.SetLinked(Other, Source, true);
        _world.SetPouring(Cup, Other, true);
        Assert.Equal(new[] { .2, .6, 1 }, Enumerable.Range(0, 3).Select(_ => Math.Round(_world.AdvanceBeat().Hits.Single().Effects.Single().Height, 6)));

        var filter = new Filter(Cutoff: 40, Full: 60);
        Assert.Equal((40, 50, 60), (filter.CutoffAt(0), filter.CutoffAt(.5), filter.CutoffAt(1)));
        _world.SetEffect(Other, new EffectTile { Kind = EffectKind.Filter, Filter = filter });
        Assert.True(_world.EffectsOn(Source).Single().Cupped);
    }

    [Fact]
    public void A_new_cup_links_to_emitters_and_effects_and_unlinks_them_again()
    {
        var editor = new Editor(_world);
        void Tap(Hex cell) { editor.Press(cell); editor.Release(); }
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter));
        _world.SetEffect(Other, new());
        editor.Drop(new EngineTool(EngineKind.Cup), Cup);
        Assert.True(editor.Linking);
        Tap(Source);
        Tap(Other);
        Assert.Equal(new[] { (Cup, Source), (Cup, Other) }, _world.Pours);
        Tap(Source);
        Assert.Equal((Cup, Other), Assert.Single(_world.Pours));
    }

    [Fact]
    public void Links_and_the_level_stay_through_edits_and_moves_and_go_with_what_is_deleted()
    {
        Set(1, Tile(50, 0));
        _world.SetEffect(Other, new());
        _world.SetPouring(Cup, Other, true);
        _world.SetPouring(Cup, Source, true);
        _world.SetEngine(Cup, Tile(40, 0));
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter, HexDir.W));
        _world.SetEffect(Other, new EffectTile { Kind = EffectKind.Filter });
        Assert.Equal(2, _world.Pours.Count);
        _world.SetPouring(Cup, Source, false);
        _world.SetEngine(Source, new EngineTile(EngineKind.Emitter, Every: 1));
        Run(2);
        _world.MoveEngine(Cup, Free);
        _world.MoveEffect(Other, Cup);
        Assert.Equal((Free, Cup), Assert.Single(_world.Pours));
        Assert.Equal(40, _world.LevelOf(Free));
        _world.SetEngine(Free, new EngineTile(EngineKind.Kill));
        Assert.Empty(_world.Pours);
        Assert.Equal(0, _world.LevelOf(Free));
    }

    [Fact]
    public void Cups_and_their_links_are_saved()
    {
        Set(1, Tile(35, 7, true));
        _world.SetEffect(Other, new(EffectKind.Filter, new(1, 2, 3, 4, 5), new(Full: 12)));
        _world.SetPouring(Cup, Other, true);
        _world.SetPouring(Cup, Source, true);
        var back = new World(3);
        GridSave.Read(back, GridSave.Write(_world), 8);
        Assert.Equal((35, 7, true), (back.Engines[Cup].Fill, back.Engines[Cup].Decay, back.Engines[Cup].StaysFull));
        Assert.Equal(_world.Effects, back.Effects);
        Assert.Equal(_world.Pours.ToHashSet(), back.Pours.ToHashSet());
    }
}
