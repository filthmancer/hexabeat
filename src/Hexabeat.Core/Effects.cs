using System.Text.Json.Serialization;

namespace Hexabeat.Core;

public enum EffectKind { Adsr, Filter }

/// <summary>
/// How loud a note is over its life: up to full (attack), down to a level (decay), held there until the note's length
/// is up (sustain), then down to nothing (release).
/// </summary>
/// <param name="Attack">A time setting, 0 to <see cref="MaxTime"/>. See <see cref="Ms"/>.</param>
/// <param name="Sustain">A level, 0 to <see cref="MaxSustain"/>.</param>
/// <param name="Empty">How high the whole of it is while the cups linked to it are empty, out of <see cref="MaxSustain"/>. It is at its full height when they are full.</param>
public sealed record Envelope(int Attack = 2, int Decay = 12, int Sustain = 10, int Release = 14, int Empty = 4)
{
    public const int MaxTime = 40, MaxSustain = 20;

    /// <summary>Shorter than this and the sound clicks.</summary>
    private const double MinSeconds = .003;
    /// <summary>Straight lines that make up each curve down.</summary>
    private const int CurveParts = 8;

    /// <summary>What a time setting comes to, up to 2 seconds. It goes up in ever larger steps, so short times can be set finely.</summary>
    public static double Ms(int time) => 1.25 * time * time;

    private static double Seconds(int time) => Math.Max(MinSeconds, Ms(time) / 1000);

    [JsonIgnore]
    public double SustainLevel => Sustain / (double)MaxSustain;

    [JsonIgnore]
    public double EmptyLevel => Empty / (double)MaxSustain;

    /// <summary>How high the whole of it is, 0 to 1, with its cups this full, 0 to 1.</summary>
    public double HeightAt(double cups) => EmptyLevel + (1 - EmptyLevel) * cups;

    /// <summary>A curve down, or up, from one level to another: steep at first. <paramref name="part"/> is 0 at the start and 1 at the end.</summary>
    private static double Fall(double from, double to, double part) => to + (from - to) * (1 - part) * (1 - part);

    /// <summary>
    /// The loudness, 0 to 1, of a note held for this long, as points to draw straight lines between. A note shorter than
    /// the attack and decay is let go from wherever it has got to.
    /// </summary>
    public IReadOnlyList<(double At, double Level)> Points(double held)
    {
        double attack = Seconds(Attack), decay = Seconds(Decay), release = Seconds(Release);
        double LevelAt(double t) => t < attack ? t / attack : Fall(1, SustainLevel, Math.Min(1, (t - attack) / decay));

        var points = new List<(double At, double Level)> { (0, 0) };
        for (int i = 0; i <= CurveParts; i++)
        {
            double at = attack + decay * i / CurveParts;
            if (at < held) points.Add((at, LevelAt(at)));
        }
        double last = LevelAt(held);
        for (int i = 0; i <= CurveParts; i++)
        {
            double part = i / (double)CurveParts;
            points.Add((held + release * part, Fall(last, 0, part)));
        }
        return points;
    }
}

public enum FilterType { LowPass, HighPass, BandPass }

/// <summary>Which pitches in a sound come through.</summary>
/// <param name="Cutoff">Semitones up from <see cref="LowestHertz"/>.</param>
/// <param name="Resonance">How much the pitches at the cutoff stand out, in decibels.</param>
/// <param name="Sweep">How far an envelope linked to it takes the cutoff at its fullest, up or down, in parts of an octave.</param>
/// <param name="Full">Where the cutoff is, counted as <paramref name="Cutoff"/> is, when the cups linked to it are full. It is at <paramref name="Cutoff"/> when they are empty.</param>
public sealed record Filter(FilterType Type = FilterType.LowPass, int Cutoff = 54, int Resonance = 3, int Sweep = Filter.DefaultSweep, int Full = Filter.DefaultFull)
{
    public const int SweepsPerOctave = 2;
    public const int DefaultSweep = 3 * SweepsPerOctave, MaxSweep = 5 * SweepsPerOctave;
    public const int SemitonesPerSweep = 12 / SweepsPerOctave;

    public const double LowestHertz = 40;
    /// <summary>About 15 kHz.</summary>
    public const int MaxCutoff = 103;
    public const int MaxResonance = 15;
    /// <summary>About 3.6 kHz.</summary>
    public const int DefaultFull = 78;

    /// <summary>Only for drawing the curve. The device's own rate makes a difference just at the very top.</summary>
    private const double SampleRate = 48000;

    /// <summary>Where the cutoff gets to when an envelope is at its fullest.</summary>
    public int SweptCutoff => Math.Clamp(Cutoff + Sweep * SemitonesPerSweep, 0, MaxCutoff);

    /// <summary>Where the cutoff is, before any sweep, with its cups this full, 0 to 1.</summary>
    public double CutoffAt(double cups) => Cutoff + (Full - Cutoff) * cups;

    public double Hertz => HertzAt(Cutoff);
    public static double HertzAt(double cutoff) => LowestHertz * Math.Pow(2, cutoff / 12);

    /// <summary>Resonance as a ratio, which a band-pass filter is set by.</summary>
    public double Ratio => Math.Pow(10, Resonance / 20.0);

    /// <summary>How much of a frequency comes through, in decibels, by the formulas browsers use for these filters.</summary>
    public double DecibelsAt(double hertz)
    {
        double w0 = 2 * Math.PI * Hertz / SampleRate, cos = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * Ratio);
        var (b0, b1, b2) = Type switch
        {
            FilterType.LowPass => ((1 - cos) / 2, 1 - cos, (1 - cos) / 2),
            FilterType.HighPass => ((1 + cos) / 2, -1 - cos, (1 + cos) / 2),
            _ => (alpha, 0, -alpha),
        };
        double w = 2 * Math.PI * hertz / SampleRate;
        double Size(double c0, double c1, double c2) =>
            double.Hypot(c0 + c1 * Math.Cos(w) + c2 * Math.Cos(2 * w), c1 * Math.Sin(w) + c2 * Math.Sin(2 * w));
        return 20 * Math.Log10(Math.Max(1e-6, Size(b0, b1, b2) / Size(1 + alpha, -2 * cos, 1 - alpha)));
    }

    /// <summary>
    /// The same so many semitones from the cutoff, wherever that is: close to <see cref="DecibelsAt"/> but at the very top.
    /// It lets a curve be drawn once and slid along as the cutoff moves.
    /// </summary>
    public double DecibelsBeside(double semitones)
    {
        double w = Math.Pow(2, semitones / 12), pass = Type switch { FilterType.LowPass => 1, FilterType.HighPass => w * w, _ => w / Ratio };
        return 20 * Math.Log10(Math.Max(1e-6, pass / double.Hypot(1 - w * w, w / Ratio)));
    }
}

/// <summary>An effect on a cell. It changes the sounds it is linked to, wherever they are.</summary>
/// <param name="Kind">Which of the two it is. The settings of the other are kept for if it is switched back.</param>
public sealed record EffectTile(EffectKind Kind, Envelope Envelope, Filter Filter)
{
    public EffectTile() : this(EffectKind.Adsr, new Envelope(), new Filter()) { }
}

/// <summary>An envelope as it applies to a note.</summary>
/// <param name="Height">What its cups bring it down to, 0 to 1.</param>
public readonly record struct AppliedEnvelope(Envelope Envelope, double Height);

/// <summary>An effect as it applies to a note.</summary>
/// <param name="Height">For an envelope, as in <see cref="AppliedEnvelope"/>.</param>
/// <param name="Sweeps">The envelopes that move its cutoff, if it is a filter. They add up.</param>
/// <param name="Cupped">Cups move its cutoff, if it is a filter. They go on doing so as the note sounds, so that is not worked out here.</param>
public sealed record AppliedEffect(Hex At, EffectTile Tile, double Height, IReadOnlyList<AppliedEnvelope> Sweeps, bool Cupped);
