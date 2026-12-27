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

    [Fact]
    public void An_export_holds_the_timing_and_the_whole_saved_grid()
    {
        foreach (var kind in Enum.GetValues<EngineKind>()) _world.SetEngine(new((int)kind, 0), new EngineTile(kind));
        _world.SetSound(new(0, 0), new SoundTile(Sound.Tone, 4));

        var root = System.Text.Json.Nodes.JsonNode.Parse(GridSave.Export(_world, 95))!;

        Assert.Equal(95, (int)root["Bpm"]!);
        Assert.Equal(GridSave.Write(_world), root["Grid"]!.ToJsonString());
    }
}
