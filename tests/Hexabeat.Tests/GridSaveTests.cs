using Hexabeat.Core;
using Xunit;

namespace Hexabeat.Tests;

public class GridSaveTests
{
    private readonly World _world = new(3);

    [Fact]
    public void A_saved_grid_reads_back_the_same()
    {
        _world.SetEngine(new(0, 0), new EngineTile(EngineKind.Emitter, HexDir.NW, Every: 6, Offset: 3, Life: 40));
        _world.SetEngine(new(-1, 2), new EngineTile(EngineKind.Arrow, new[] { new Way(HexDir.W, 5), new Way(HexDir.SE) }, Sequential: true));
        _world.SetEngine(new(1, 1), new EngineTile(EngineKind.Kill) with { Rest = 12 });
        _world.SetSound(new(0, 0), new SoundTile(Sound.Tone, -7, 10, Wave.Saw));
        _world.SetSound(new(1, 0), new SoundTile(Sound.Drum, 4, 1, Drum: Drum.Snare));
        _world.SetSound(new(2, 0), new SoundTile(Sound.Guitar, -24, 6));

        var back = new World(3);
        GridSave.Read(back, GridSave.Write(_world), 8);

        Assert.Equal(3, back.Engines.Count);
        foreach (var (cell, tile) in _world.Engines)
        {
            Assert.Equal(tile.Ways, back.Engines[cell].Ways);
            Assert.Equal(tile, back.Engines[cell] with { Ways = tile.Ways });
        }
        Assert.Equal(_world.Sounds, back.Sounds);
    }

    [Fact]
    public void Switched_cells_read_back_and_an_older_save_has_none()
    {
        var world = new World(4, extraRows: 3);
        world.SetEnabled(new(0, 0), false);
        world.SetEnabled(new(0, -5), true);
        var back = new World(4, extraRows: 3);
        GridSave.Read(back, GridSave.Write(world), 8);
        Assert.Equal(world.Cells.Where(world.IsEnabled), back.Cells.Where(back.IsEnabled));

        var older = new World(4, extraRows: 3);
        GridSave.Read(older, """{"Sounds":[{"Q":4,"R":-4,"Sound":"tone"}]}""", 8);
        Assert.Equal(new Hex(4, -4), Assert.Single(older.Sounds).Key);
        Assert.Equal(older.Cells.Where(older.StartsEnabled), older.Cells.Where(older.IsEnabled));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("""{"Engines":[null,{"Q":0,"R":0,"Kind":"Gone","Ways":[{"Dir":"E"}]},{"Q":0,"R":0,"Kind":"Arrow","Ways":[{"Dir":"9"}]}],"Sounds":[{"Q":0,"R":0,"Sound":"gone"},{"Q":9,"R":0,"Sound":"sine"}]}""")]
    public void What_cannot_be_read_is_left_out(string json)
    {
        GridSave.Read(_world, json, 8);
        Assert.Empty(_world.Engines);
        Assert.Empty(_world.Sounds);
    }

    [Fact]
    public void Settings_out_of_range_are_brought_within_it()
    {
        GridSave.Read(_world, """{"Engines":[{"Q":0,"R":0,"Kind":"Emitter","Ways":[{"Dir":"E","Weight":0}],"Every":0,"Offset":5,"Life":999}],"Sounds":[{"Q":0,"R":0,"Sound":"sine","Pitch":99,"Length":0}]}""", 8);
        var tile = _world.Engines[new(0, 0)];
        Assert.Equal((1, 0, EngineTile.MaxLife, 1), (tile.Every, tile.Offset, tile.Life, tile.TotalWeight));
        Assert.Equal(new SoundTile(Sound.Tone, SoundTile.MaxPitch, 1), _world.Sounds[new(0, 0)]);
    }

    [Fact]
    public void A_sine_saved_before_it_was_a_tone_with_settings_gets_the_defaults()
    {
        GridSave.Read(_world, """{"Sounds":[{"Q":0,"R":0,"Sound":"sine","Pitch":3}]}""", 8);
        Assert.Equal(new SoundTile(Sound.Tone, 3), _world.Sounds[new(0, 0)]);
    }

    [Theory]
    [InlineData(4, 8, 2)]
    [InlineData(32, 8, 16)]
    [InlineData(1, 8, 1)]
    [InlineData(3, 8, 2)]
    [InlineData(3, 16, 2)]
    [InlineData(1, 4, 1)]
    public void A_length_saved_in_sixteenths_becomes_beats(int sixteenths, int beatUnit, int beats)
    {
        GridSave.Read(_world, $$"""{"Sounds":[{"Q":0,"R":0,"Sound":"sine","Length":{{sixteenths}}}]}""", beatUnit);
        Assert.Equal(beats, _world.Sounds[new(0, 0)].Length);
    }

    /// <summary>One of everything, with nothing at its default.</summary>
    private const string Older = """
        {"Engines":[{"Q":0,"R":0,"Kind":"Emitter","Ways":[{"Dir":"NW","Weight":1}],"Every":6,"Offset":3,"Life":40,"Sequential":false,"Rest":0,"Fill":25,"Decay":2,"StaysFull":false,"Links":[],"BeatUnit":16},
        {"Q":-1,"R":2,"Kind":"Arrow","Ways":[{"Dir":"W","Weight":5},{"Dir":"SE","Weight":1}],"Every":8,"Offset":0,"Life":16,"Sequential":true,"Rest":0,"Fill":25,"Decay":2,"StaysFull":false,"Links":[],"BeatUnit":8},
        {"Q":1,"R":1,"Kind":"Kill","Ways":[{"Dir":"E","Weight":1}],"Every":8,"Offset":0,"Life":16,"Sequential":false,"Rest":12,"Fill":25,"Decay":2,"StaysFull":false,"Links":[],"BeatUnit":8},
        {"Q":2,"R":1,"Kind":"Cup","Ways":[{"Dir":"E","Weight":1}],"Every":8,"Offset":0,"Life":16,"Sequential":false,"Rest":0,"Fill":40,"Decay":0,"StaysFull":true,"Links":[{"Q":0,"R":0},{"Q":-2,"R":0}],"BeatUnit":8}],
        "Sounds":[{"Q":0,"R":0,"Sound":"tone","Pitch":-7,"Beats":10,"Wave":"Saw","Drum":"Bass"},{"Q":1,"R":0,"Sound":"drum","Pitch":4,"Beats":1,"Wave":"Sine","Drum":"Snare"}],
        "Effects":[{"Q":-2,"R":0,"Kind":"Adsr","Envelope":{"Attack":1,"Decay":2,"Sustain":3,"Release":4,"Empty":5},"Filter":{"Type":"LowPass","Cutoff":54,"Resonance":3,"Sweep":6,"Full":78},"Links":[{"Q":0,"R":0},{"Q":1,"R":0}],"Sweeps":[{"Q":-2,"R":1}]},
        {"Q":-2,"R":1,"Kind":"Filter","Envelope":{"Attack":2,"Decay":12,"Sustain":10,"Release":14,"Empty":4},"Filter":{"Type":"BandPass","Cutoff":10,"Resonance":9,"Sweep":-2,"Full":90},"Links":[{"Q":1,"R":0}],"Sweeps":[]}],
        "Cells":[{"Q":3,"R":0,"Enabled":false}],"BeatUnit":8}
        """;

    /// <summary>
    /// The same, packed. This is on people's devices: if this fails after a change, saves would be read as something
    /// else, so put the change right rather than this.
    /// </summary>
    private const string Packed = "1{e[{kEw[{dv}]v6o3i40u16}{q-1r2kAw[{dwh5}{df}]j+}{q1r1kKw[{de}]z12}{q2r1kCw[{de}]a40y0x+l[{}{q-2}]}]"
        + "s[{Stp-7b10WZ}{q1Sdp4b1DR}]f[{q-2kaE{A1y2U3R4M5}F{}l[{}{q1}]m[{q-2r1}]}{q-2r1kFE{}F{TIC10Q9P-2L90}l[{q1}]}]c[{q3}]u8}";

    private static void AssertSame(World expected, World actual)
    {
        Assert.Equal(expected.Engines.Keys, actual.Engines.Keys);
        foreach (var (cell, tile) in expected.Engines)
        {
            Assert.Equal(tile.Ways, actual.Engines[cell].Ways);
            Assert.Equal(tile, actual.Engines[cell] with { Ways = tile.Ways });
        }
        Assert.Equal(expected.Sounds, actual.Sounds);
        Assert.Equal(expected.Effects, actual.Effects);
        Assert.Equal(expected.Links, actual.Links);
        Assert.Equal(expected.Pours, actual.Pours);
        Assert.Equal(expected.Cells.Where(expected.IsEnabled), actual.Cells.Where(actual.IsEnabled));
    }

    [Fact]
    public void An_older_save_in_JSON_packs_and_reads_back_the_same()
    {
        GridSave.Read(_world, Older);
        Assert.Equal((4, 2, 2, 3, 2), (_world.Engines.Count, _world.Sounds.Count, _world.Effects.Count, _world.Links.Count, _world.Pours.Count));
        Assert.Equal(16, _world.Engines[new(0, 0)].BeatUnit);
        Assert.Equal(Packed, GridSave.Write(_world));

        var back = new World(3);
        GridSave.Read(back, Packed);
        AssertSame(_world, back);
        Assert.Equal(Packed, GridSave.Write(back));
    }

    [Fact]
    public void A_packed_save_cut_short_changes_nothing()
    {
        for (int length = 0; length < Packed.Length; length++) GridSave.Read(_world, Packed[..length]);
        GridSave.Read(_world, Packed + "}");
        GridSave.Read(_world, "1" + new string('[', 100_000));
        Assert.Empty(_world.Engines);
        Assert.Empty(_world.Sounds);
        Assert.Equal(_world.Cells, _world.Cells.Where(_world.IsEnabled));
    }

    [Fact]
    public void An_export_holds_the_tempo_and_the_whole_saved_grid()
    {
        GridSave.Read(_world, Older);
        Assert.Equal("1{t95g" + Packed[1..] + "}", GridSave.Export(_world, 95));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"Q":[1,-2,{},3.5,true,false,null,"E"],"New key":"a|b\\c d","Kind":""}""")]
    public void Any_JSON_packs_and_unpacks(string json)
    {
        string packed = CompactJson.Write(System.Text.Json.Nodes.JsonNode.Parse(json));
        Assert.Equal(json, CompactJson.Read(packed)?.ToJsonString() ?? "null");
    }

    [Fact]
    public void Everything_a_save_holds_has_a_letter()
    {
        foreach (var kind in Enum.GetValues<EngineKind>()) _world.SetEngine(new((int)kind - 1, 0), new EngineTile(kind) with { HoldMin = 1, HoldMax = 9 });
        for (int i = 0; i < Sound.All.Length; i++) _world.SetSound(new(i, 0), new SoundTile(Sound.All[i]));
        foreach (var wave in Enum.GetValues<Wave>()) _world.SetSound(new(-(int)wave, 1), new SoundTile(Sound.Tone, Wave: wave));
        foreach (var drum in Enum.GetValues<Drum>()) _world.SetSound(new(-(int)drum + 1, 2), new SoundTile(Sound.Drum, Drum: drum));
        foreach (var type in Enum.GetValues<FilterType>()) _world.SetEffect(new((int)type, -3), new EffectTile { Kind = EffectKind.Filter, Filter = new(type) });
        Assert.DoesNotContain("|", GridSave.Write(_world) + Packed);
    }
}
