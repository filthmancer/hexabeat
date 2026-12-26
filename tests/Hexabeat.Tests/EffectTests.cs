using Hexabeat.Core;
using Xunit;

namespace Hexabeat.Tests;

public class EffectTests
{
    private static readonly Hex A = new(0, 0), B = new(1, 0), C = new(2, 0), D = new(0, 1);
    private readonly World _world = new(3);
    private readonly Editor _editor;

    public EffectTests()
    {
        _editor = new(_world);
        _world.SetSound(B, new SoundTile(Sound.Tone));
        _world.SetSound(C, new SoundTile(Sound.Tone));
    }

    private void Stroke(params Hex[] cells)
    {
        _editor.Press(cells[0]);
        foreach (var cell in cells.Skip(1)) _editor.Drag(cell);
        _editor.Release();
    }

    [Fact]
    public void A_new_effect_links_to_the_sounds_pressed_or_dragged_over_and_unlinks_them_again()
    {
        _editor.Pick(new EffectTool());
        Stroke(A);
        Assert.True(_editor.Linking);
        Stroke(B, C);
        Assert.True(_world.Linked(A, B) && _world.Linked(A, C));
        Stroke(C);
        Assert.False(_world.Linked(A, C));

        // An empty cell only ends the linking.
        Stroke(D);
        Assert.False(_editor.Linking);
        Assert.Equal(new Selection(A, Layer.Effect), _editor.Selected);
        Stroke(B);
        Assert.Equal(new Selection(B, Layer.Sound), _editor.Selected);
        Assert.True(_world.Linked(A, B));
    }

    [Fact]
    public void Links_follow_what_is_moved_and_go_with_what_is_deleted()
    {
        _world.SetEffect(A, new());
        _world.SetLinked(A, B, true);
        _world.SetLinked(A, C, true);
        Stroke(A, D);
        Stroke(B, A);
        Assert.Equal(new[] { (D, A), (D, C) }, _world.Links.OrderBy(l => l.Sound.Q));
        _world.RemoveSound(C);
        Assert.Equal((D, A), Assert.Single(_world.Links));
        _world.SetEngine(D, new EngineTile(EngineKind.Arrow));
        Assert.Empty(_world.Effects);
        Assert.Empty(_world.Links);
    }

    [Fact]
    public void A_sound_goes_off_with_every_effect_linked_to_it()
    {
        var filter = new EffectTile { Kind = EffectKind.Filter };
        _world.SetEffect(A, new());
        _world.SetEffect(D, filter);
        _world.SetLinked(A, B, true);
        _world.SetLinked(D, B, true);
        _world.SetEngine(B, new EngineTile(EngineKind.Emitter));
        Assert.Equal(new[] { new EffectTile(), filter }, Assert.Single(_world.AdvanceBeat().Hits).Effects.Select(e => e.Tile));
    }

    [Fact]
    public void Effects_and_links_are_saved()
    {
        _world.SetEffect(A, new(EffectKind.Filter, new(1, 2, 3, 4), new(FilterType.BandPass, 50, 6, -4)));
        _world.SetEffect(D, new());
        _world.SetLinked(A, C, true);
        _world.SetSweeping(D, A, true);
        var back = new World(3);
        GridSave.Read(back, GridSave.Write(_world), 8);
        Assert.Equal(_world.Effects, back.Effects);
        Assert.Equal(_world.Links, back.Links);
        Assert.Equal(new[] { (D, A) }, back.Sweeps);
    }

    [Fact]
    public void An_adsr_sweeps_the_filters_it_is_linked_to()
    {
        var filter = new EffectTile { Kind = EffectKind.Filter };
        _world.SetEffect(D, filter);
        _world.SetLinked(D, C, true);
        _editor.Drop(new EffectTool(), A);
        Stroke(D);
        Assert.Equal(new AppliedEnvelope(new Envelope(), 1), Assert.Single(Assert.Single(_world.EffectsOn(C)).Sweeps));
        Assert.Equal(new[] { C }, _world.SoundsOf(A));

        // It does nothing between two of a kind, and is there again once they differ.
        _world.SetEffect(D, new());
        Assert.Empty(_world.Sweeps);
        _world.SetEffect(D, filter);
        _world.MoveEffect(D, new(-1, 0));
        _world.MoveEffect(A, D);
        Assert.Equal((D, new Hex(-1, 0)), Assert.Single(_world.Sweeps));
        _world.RemoveEffect(new(-1, 0));
        Assert.Empty(_world.Sweeps);
    }

    [Fact]
    public void Linking_a_cell_with_a_filter_and_a_sound_goes_through_them()
    {
        _world.SetEffect(B, new EffectTile { Kind = EffectKind.Filter });
        _editor.Drop(new EffectTool(), A);
        var seen = Enumerable.Range(0, 4).Select(_ =>
        {
            Stroke(B);
            return (_world.Sweeping(A, B), _world.Linked(A, B));
        }).ToArray();
        Assert.Equal(new[] { (true, false), (false, true), (true, true), (false, false) }, seen);
    }

    [Fact]
    public void An_envelope_rises_falls_to_its_level_and_lets_go_at_the_end_of_the_note()
    {
        // 125 ms, 125 ms, half, 500 ms.
        var envelope = new Envelope(10, 10, 10, 20);
        var points = envelope.Points(1);
        Assert.Contains((.125, 1.0), points);
        Assert.Contains((.25, .5), points);
        Assert.Contains((1.0, .5), points);
        Assert.Equal((1.5, 0.0), points[^1]);
        Assert.Equal(points.OrderBy(p => p.At), points);
        // Let go part of the way up.
        Assert.Equal(.5, envelope.Points(.0625).Max(p => p.Level), 6);
    }

    [Fact]
    public void A_filter_cuts_on_its_side_of_the_cutoff()
    {
        var low = new Filter(FilterType.LowPass, 60, 6);
        Assert.Equal(6, low.DecibelsAt(low.Hertz), 3);
        Assert.Equal(0, low.DecibelsAt(40), 1);
        Assert.True(low.DecibelsAt(low.Hertz * 4) < -20);
        var high = low with { Type = FilterType.HighPass };
        Assert.True(high.DecibelsAt(low.Hertz / 4) < -20);
        var band = low with { Type = FilterType.BandPass };
        Assert.Equal(0, band.DecibelsAt(low.Hertz), 3);
        Assert.True(band.DecibelsAt(low.Hertz * 4) < -10);
        foreach (var filter in new[] { low, high, band })
        {
            foreach (int beside in new[] { -30, -5, 0, 5, 20 }) Assert.Equal(filter.DecibelsAt(Filter.HertzAt(60 + beside)), filter.DecibelsBeside(beside), .5);
        }
    }
}
