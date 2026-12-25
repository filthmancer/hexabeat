namespace Hexabeat.Core;

public enum EngineKind { Emitter }

/// <summary>An engine item on a cell, the way it faces and when it goes off.</summary>
/// <param name="Every">Steps from one signal to the next.</param>
/// <param name="Offset">Steps into each round that the signal goes out: 0 up to, not including, <paramref name="Every"/>.</param>
public sealed record EngineTile(EngineKind Kind, HexDir Dir = HexDir.E, int Every = EngineTile.DefaultEvery, int Offset = 0)
{
    public const int DefaultEvery = 4 * World.StepsPerBeat, MaxEvery = 16 * World.StepsPerBeat;

    public bool EmitsOn(int step) => step % Every == Offset;

    /// <summary>The same tile with another <see cref="Every"/>, its offset brought within the new round.</summary>
    public EngineTile WithEvery(int every) => this with { Every = every, Offset = Math.Min(Offset, every - 1) };
}

/// <summary>A sound item. How it looks on the board is the <c>.sound-{Id}</c> rule in app.css.</summary>
/// <param name="Wave">A Web Audio oscillator type: sine, triangle, square or sawtooth.</param>
/// <param name="Frequency">Pitch in Hz, before a tile's own pitch setting.</param>
/// <param name="Seconds">How long the note takes to die away.</param>
public sealed record Sound(string Id, string Name, string Wave, double Frequency, double Seconds)
{
    public static readonly Sound Sine = new("sine", "Sine", "sine", 440, .5);

    /// <summary>Every sound, in the order the Sounds panel lists them.</summary>
    public static readonly Sound[] All = { Sine };
}

/// <summary>A sound on a cell.</summary>
/// <param name="Pitch">Semitones up or down from the sound's own pitch.</param>
public sealed record SoundTile(Sound Sound, int Pitch = 0)
{
    public const int MinPitch = -12, MaxPitch = 12;

    private static readonly string[] Notes = { "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B" };

    public double Frequency => Sound.Frequency * Math.Pow(2, Pitch / 12.0);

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
