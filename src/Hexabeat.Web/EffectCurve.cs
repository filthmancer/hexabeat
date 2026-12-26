using Hexabeat.Core;

namespace Hexabeat.Web;

/// <summary>The line of an effect's graph, in a drawing <see cref="Width"/> by <see cref="Height"/>.</summary>
public static class EffectCurve
{
    public const double Width = 200, Height = 100;

    // The envelope: attack, decay and release get as much width as their settings, and the held part always the same.
    public const double Base = 92;
    private const double Left = 8, Top = 10, TimeWidth = 51, HoldWidth = 31;
    // The filter: decibels up from the bottom, and pitch across.
    private const double MinDb = -30, MaxDb = 20;

    public static double AttackX(Envelope e) => Left + TimeWidth * e.Attack / Envelope.MaxTime;
    public static double DecayX(Envelope e) => AttackX(e) + TimeWidth * e.Decay / Envelope.MaxTime;
    public static double HoldX(Envelope e) => DecayX(e) + HoldWidth;
    public static double ReleaseX(Envelope e) => HoldX(e) + TimeWidth * e.Release / Envelope.MaxTime;
    public static double LevelY(double level) => Base + (Top - Base) * level;

    /// <summary>The time setting for a distance across the graph, and the level for a height.</summary>
    public static int TimeFor(double width) => (int)Math.Round(Math.Clamp(width / TimeWidth, 0, 1) * Envelope.MaxTime);
    public static int SustainFor(double y) => (int)Math.Round(Math.Clamp((Base - y) / (Base - Top), 0, 1) * Envelope.MaxSustain);

    public static double CutoffX(double cutoff) => Width * cutoff / Filter.MaxCutoff;
    public static double DecibelsY(double db) => Height * (MaxDb - Math.Max(db, 2 * MinDb)) / (MaxDb - MinDb);
    public static int CutoffFor(double x) => (int)Math.Round(Math.Clamp(x / Width, 0, 1) * Filter.MaxCutoff);
    public static int ResonanceFor(double y) => (int)Math.Round(Math.Clamp(MaxDb - y / Height * (MaxDb - MinDb), 0, Filter.MaxResonance));

    public static string Path(EffectTile tile) => tile.Kind == EffectKind.Adsr ? Path(tile.Envelope, 0, 0, 1, 1) : Path(tile.Filter, 0, 0, 1, 1, 100);

    /// <summary>A filter's line with its cutoff at nothing across, long enough either way to fill the graph wherever it is slid to.</summary>
    public static string Sliding(Filter f) => Sliding(f, 0, 0, 1, 1, 200);

    // The middle of a cell, and the envelope's foot in it.
    private const double IconWidth = .96, IconHeight = .6;
    public const double IconBase = IconHeight / 2;
    public static string IconSliding(Filter f) => Sliding(f, -IconWidth / 2, -IconHeight / 2, IconWidth / Width, IconHeight / Height, 60);
    public static double IconSlide(double cutoff) => IconWidth / Width * CutoffX(cutoff);

    private static string Sliding(Filter f, double x0, double y0, double sx, double sy, int parts) =>
        "M" + string.Join('L', Enumerable.Range(0, parts + 1).Select(i =>
        {
            double beside = Filter.MaxCutoff * (2.0 * i / parts - 1);
            return FormattableString.Invariant($"{x0 + sx * CutoffX(beside):0.###} {y0 + sy * Math.Min(Height, DecibelsY(f.DecibelsBeside(beside))):0.###}");
        }));

    /// <summary>The same line small and round the origin, for the middle of a cell. An envelope is stretched to fill it, or short ones would not show.</summary>
    public static string IconPath(EffectTile tile)
    {
        const double w = IconWidth, h = IconHeight;
        if (tile.Kind == EffectKind.Filter) return Path(tile.Filter, -w / 2, -h / 2, w / Width, h / Height, 24);
        double x = w / (ReleaseX(tile.Envelope) - Left), y = h / (Base - Top);
        return Path(tile.Envelope, -w / 2 - Left * x, -h / 2 - Top * y, x, y);
    }

    private static string Path(Envelope e, double x0, double y0, double sx, double sy)
    {
        string P(double x, double y) => FormattableString.Invariant($"{x0 + sx * x:0.###} {y0 + sy * y:0.###}");
        double attack = AttackX(e), decay = DecayX(e), hold = HoldX(e), release = ReleaseX(e), level = LevelY(e.SustainLevel);
        // These curves are just the ones the envelope is played with.
        return $"M{P(Left, Base)}L{P(attack, Top)}Q{P((attack + decay) / 2, level)} {P(decay, level)}L{P(hold, level)}Q{P((hold + release) / 2, Base)} {P(release, Base)}";
    }

    private static string Path(Filter f, double x0, double y0, double sx, double sy, int parts) =>
        "M" + string.Join('L', Enumerable.Range(0, parts + 1).Select(i =>
        {
            double cutoff = Filter.MaxCutoff * i / (double)parts;
            double y = Math.Min(Height, DecibelsY(f.DecibelsAt(Filter.HertzAt(cutoff))));
            return FormattableString.Invariant($"{x0 + sx * CutoffX(cutoff):0.###} {y0 + sy * y:0.###}");
        }));
}
