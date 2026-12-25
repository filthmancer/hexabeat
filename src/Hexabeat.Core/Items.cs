namespace Hexabeat.Core;

public enum EngineKind { Emitter }

/// <summary>An engine item on a cell, and the way it faces.</summary>
public sealed record EngineTile(EngineKind Kind, HexDir Dir);

/// <summary>A sound item. How it looks on the board is the <c>.sound-{Id}</c> rule in app.css.</summary>
/// <param name="Wave">A Web Audio oscillator type: sine, triangle, square or sawtooth.</param>
/// <param name="Frequency">Pitch, in Hz.</param>
/// <param name="Seconds">How long the note takes to die away.</param>
public sealed record Sound(string Id, string Name, string Wave, double Frequency, double Seconds)
{
    public static readonly Sound Sine = new("sine", "Sine", "sine", 440, .5);

    /// <summary>Every sound, in the order the Sounds panel lists them.</summary>
    public static readonly Sound[] All = { Sine };
}
