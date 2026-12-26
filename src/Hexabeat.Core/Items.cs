namespace Hexabeat.Core;

public enum EngineKind { Emitter, Arrow }

/// <summary>A direction an engine item can send a signal, and how likely it is next to the item's others.</summary>
public readonly record struct Way(HexDir Dir, int Weight = 1)
{
    public const int MaxWeight = 9;
}

/// <summary>An engine item on a cell, the ways it faces and, for an emitter, when it goes off.</summary>
/// <param name="Ways">At least one, each in its own direction. Only an arrow can have more than one.</param>
/// <param name="Every">Beats from one signal to the next. A beat is one step.</param>
/// <param name="Offset">Beats into each round that the signal goes out: 0 up to, not including, <paramref name="Every"/>.</param>
/// <param name="Life">Steps a signal takes from the emitter before it dies.</param>
public sealed record EngineTile(EngineKind Kind, IReadOnlyList<Way> Ways, int Every = EngineTile.DefaultEvery, int Offset = 0, int Life = EngineTile.DefaultLife)
{
    public const int DefaultEvery = 8, MaxEvery = 32;
    public const int DefaultLife = 16, MaxLife = 64;
    public const int MaxWays = 6;

    public EngineTile(EngineKind kind, HexDir dir = HexDir.E, int Every = DefaultEvery, int Offset = 0, int Life = DefaultLife)
        : this(kind, new[] { new Way(dir) }, Every, Offset, Life) { }

    public HexDir Dir => Ways[0].Dir;
    public int TotalWeight => Ways.Sum(w => w.Weight);

    public bool EmitsOn(int step) => step % Every == Offset;

    /// <summary>The same tile with another <see cref="Every"/>, its offset brought within the new round.</summary>
    public EngineTile WithEvery(int every) => this with { Every = every, Offset = Math.Min(Offset, every - 1) };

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

/// <summary>A sound item. How it looks on the board is the <c>.sound-{Id}</c> rule in app.css.</summary>
/// <param name="Wave">A Web Audio oscillator type: sine, triangle, square or sawtooth.</param>
/// <param name="Frequency">Pitch in Hz, before a tile's own pitch setting.</param>
public sealed record Sound(string Id, string Name, string Wave, double Frequency)
{
    public static readonly Sound Sine = new("sine", "Sine", "sine", 440);

    /// <summary>Every sound, in the order the Sounds panel lists them.</summary>
    public static readonly Sound[] All = { Sine };
}

/// <summary>A sound on a cell.</summary>
/// <param name="Pitch">Semitones up or down from the sound's own pitch.</param>
/// <param name="Length">How long the note takes to die away, in parts of a quarter note, <see cref="LengthsPerQuarter"/> to each. The beat unit does not change it.</param>
public sealed record SoundTile(Sound Sound, int Pitch = 0, int Length = SoundTile.DefaultLength)
{
    /// <summary>Finer than a step usually is, so a note can be over well before the next one.</summary>
    public const int LengthsPerQuarter = 4;
    public const int DefaultLength = LengthsPerQuarter, MaxLength = 8 * LengthsPerQuarter;
    public const int MinPitch = -12, MaxPitch = 12;

    private static readonly string[] Notes = { "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B" };

    public double Frequency => Sound.Frequency * Math.Pow(2, Pitch / 12.0);

    public double Quarters => Length / (double)LengthsPerQuarter;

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
