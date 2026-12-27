namespace Hexabeat.Core;

public enum EngineKind { Emitter, Arrow, Kill, Cup, Pause }

/// <summary>A direction an engine item can send a signal, and how likely it is next to the item's others.</summary>
public readonly record struct Way(HexDir Dir, int Weight = 1)
{
    public const int MaxWeight = 9;
}

/// <summary>An engine item on a cell, the ways it faces, for an emitter when it goes off, for a kill how long it rests, for a cup how it fills and drains, and for a pause how long it holds.</summary>
/// <param name="Ways">At least one, each in its own direction. Only an arrow can have more than one. It means nothing on a kill, a cup or a pause.</param>
/// <param name="Every">Beats of <paramref name="BeatUnit"/> from one signal to the next.</param>
/// <param name="Offset">Beats into each round that the signal goes out: 0 up to, not including, <paramref name="Every"/>.</param>
/// <param name="Life">Cells a signal moves from the emitter before it dies.</param>
/// <param name="Sequential">An arrow sends signals each of its ways in turn, in the order they are listed, rather than at random by weight.</param>
/// <param name="Rest">Beats after a kill has killed that it lets signals pass. With 0 it is always ready.</param>
/// <param name="Fill">How much a signal landing on a cup adds to it. It is full at <see cref="FullCup"/>.</param>
/// <param name="Decay">How much a cup loses each beat, evenly over it.</param>
/// <param name="StaysFull">A cup that fills up drains by its <paramref name="Decay"/>, rather than emptying over the next beat.</param>
/// <param name="BeatUnit">The note an emitter's own beat is, one of <see cref="BeatUnits"/>: 8 for an eighth. Its signals move a cell each beat, so this is its speed.</param>
/// <param name="HoldMin">The fewest steps of its own that a signal landing on a pause is held for, on top of the one it spends on any cell. Each is held for a random time from this to <paramref name="HoldMax"/>.</param>
/// <param name="HoldMax">The most. Neither means anything while a cup is linked to the pause, as that says when it lets go.</param>
public sealed record EngineTile(EngineKind Kind, IReadOnlyList<Way> Ways, int Every = EngineTile.DefaultEvery, int Offset = 0, int Life = EngineTile.DefaultLife,
    bool Sequential = false, int Rest = 0, int Fill = EngineTile.DefaultFill, int Decay = EngineTile.DefaultDecay, bool StaysFull = false, int BeatUnit = World.BeatUnit,
    int HoldMin = EngineTile.DefaultHold, int HoldMax = EngineTile.DefaultHold)
{
    public static readonly int[] BeatUnits = { 4, 8, 16 };
    public const int DefaultEvery = 8, MaxEvery = 32;
    public const int DefaultLife = 16, MaxLife = 64;
    public const int MaxWays = 6;
    public const int MaxRest = 32;
    public const int DefaultHold = 4, MaxHold = 32;
    public const int FullCup = 100;
    public const int DefaultFill = 25, DefaultDecay = 2;

    public EngineTile(EngineKind kind, HexDir dir = HexDir.E, int Every = DefaultEvery, int Offset = 0, int Life = DefaultLife)
        : this(kind, new[] { new Way(dir) }, Every, Offset, Life) { }

    public HexDir Dir => Ways[0].Dir;
    /// <summary>Whether its ways do anything, so can be aimed and turned.</summary>
    public bool Faces => Kind is EngineKind.Emitter or EngineKind.Arrow;
    public int TotalWeight => Ways.Sum(w => w.Weight);

    /// <summary>How many of the world's steps an emitter's beat takes.</summary>
    public int BeatSteps => World.StepUnit / BeatUnit;

    public bool EmitsOn(int step) => step % BeatSteps == 0 && step / BeatSteps % Every == Offset;

    /// <summary>The same tile with another <see cref="Every"/>, its offset brought within the new round.</summary>
    public EngineTile WithEvery(int every) => this with { Every = every, Offset = Math.Min(Offset, every - 1) };

    /// <summary>The same tile with another end to the range of its hold, the other end brought along if they would cross.</summary>
    public EngineTile WithHoldMin(int min) => this with { HoldMin = min, HoldMax = Math.Max(HoldMax, min) };
    public EngineTile WithHoldMax(int max) => this with { HoldMin = Math.Min(HoldMin, max), HoldMax = max };

    /// <summary>One way pointed somewhere else. A way already pointing there swaps with it.</summary>
    public EngineTile Aimed(HexDir from, HexDir to) => this with
    {
        Ways = Ways.Select(w => w.Dir == from ? w with { Dir = to } : w.Dir == to ? w with { Dir = from } : w).ToArray(),
    };

    /// <summary>Every way turned a sixth clockwise.</summary>
    public EngineTile Turned() => this with { Ways = Ways.Select(w => w with { Dir = w.Dir.Clockwise() }).ToArray() };

    /// <summary>The first direction clockwise from this one with no way in it, or null if all six are taken.</summary>
    public HexDir? FreeAfter(HexDir dir)
    {
        for (var d = dir.Clockwise(); d != dir; d = d.Clockwise())
        {
            if (Ways.All(w => w.Dir != d)) return d;
        }
        return null;
    }

    /// <summary>With one more way, in the next free direction clockwise from the last one.</summary>
    public EngineTile WithWay() => FreeAfter(Ways[^1].Dir) is { } dir ? this with { Ways = Ways.Append(new Way(dir)).ToArray() } : this;

    /// <summary>With one way fewer. The last one stays.</summary>
    public EngineTile WithoutWay(HexDir dir) => Ways.Count > 1 ? this with { Ways = Ways.Where(w => w.Dir != dir).ToArray() } : this;

    public EngineTile WithWeight(HexDir dir, int weight) =>
        this with { Ways = Ways.Select(w => w.Dir == dir ? w with { Weight = weight } : w).ToArray() };

    /// <summary>One of the ways at random, by weight.</summary>
    public HexDir Choose(Random random)
    {
        if (Ways.Count == 1) return Dir;
        int roll = random.Next(TotalWeight);
        foreach (var way in Ways)
        {
            if ((roll -= way.Weight) < 0) return way.Dir;
        }
        return Dir;
    }
}

/// <summary>The shape of a tone's wave, which is also the shape of its border.</summary>
public enum Wave { Sine, Saw }

/// <summary>What a drum sounds like. Each has its own border.</summary>
public enum Drum { Bass, Clap, Snare, Noise }

/// <summary>A sound item.</summary>
public sealed record Sound(string Id, string Name)
{
    public static readonly Sound Tone = new("tone", "Tone");
    public static readonly Sound Drum = new("drum", "Drum");
    public static readonly Sound Guitar = new("guitar", "Guitar");

    /// <summary>Every sound, in the order the Sounds panel lists them.</summary>
    public static readonly Sound[] All = { Tone, Drum, Guitar };
}

/// <summary>A sound on a cell.</summary>
/// <param name="Pitch">Semitones up or down from the sound's own pitch.</param>
/// <param name="Length">Beats the note takes to die away, of <see cref="World.BeatUnit"/> whichever signal sets it off.</param>
/// <param name="Wave">Only means anything on a tone.</param>
/// <param name="Drum">Only means anything on a drum.</param>
public sealed record SoundTile(Sound Sound, int Pitch = 0, int Length = SoundTile.DefaultLength, Wave Wave = Wave.Sine, Drum Drum = Drum.Bass)
{
    public const int DefaultLength = 2, MaxLength = 32;
    public const int MinPitch = -24, MaxPitch = 24;

    private static readonly string[] Notes = { "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B" };

    /// <summary>In Hz, before <see cref="Pitch"/>. For drums of noise, it is the middle of the band they are heard in.</summary>
    private double BaseFrequency => this switch
    {
        { Sound: var s } when s == Sound.Tone => 440,
        // An octave under the tone, so the two are in tune at the same pitch, and the range is about a guitar's own.
        { Sound: var s } when s == Sound.Guitar => 220,
        { Drum: Drum.Bass } => 50,
        { Drum: Drum.Clap } => 1100,
        { Drum: Drum.Snare } => 185,
        _ => 3000,
    };

    public double Frequency => BaseFrequency * Math.Pow(2, Pitch / 12.0);

    /// <summary>It is heard as a note, so <see cref="Note"/> means something. A drum is not.</summary>
    public bool HasNote => Sound != Sound.Drum;

    /// <summary>The nearest note, such as A4 for 440 Hz.</summary>
    public string Note
    {
        get
        {
            int midi = (int)Math.Round(69 + 12 * Math.Log2(Frequency / 440));
            return Notes[midi % 12] + (midi / 12 - 1);
        }
    }
}
