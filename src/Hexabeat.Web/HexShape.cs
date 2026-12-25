using Hexabeat.Core;

namespace Hexabeat.Web;

/// <summary>Where cells go in the board's drawing, whose unit is the distance from a cell's middle to its corners.</summary>
public static class HexShape
{
    private static readonly double Root3 = Math.Sqrt(3);

    public static double X(Hex cell) => Root3 * (cell.Q + cell.R / 2.0);
    public static double Y(Hex cell) => 1.5 * cell.R;

    public static string Translate(Hex cell) => FormattableString.Invariant($"translate({X(cell):0.####} {Y(cell):0.####})");

    /// <summary>A hexagon's points for a polygon, starting from the top corner.</summary>
    public static string Points(double size) => string.Join(' ', Enumerable.Range(0, 6).Select(i =>
    {
        double angle = Math.PI / 3 * i - Math.PI / 2;
        return FormattableString.Invariant($"{size * Math.Cos(angle):0.####},{size * Math.Sin(angle):0.####}");
    }));

    /// <summary>The viewBox that just fits a grid of this many rings.</summary>
    public static string ViewBox(int radius)
    {
        double w = Root3 * (2 * radius + 1) + .2, h = 3 * radius + 2.2;
        return FormattableString.Invariant($"{-w / 2:0.###} {-h / 2:0.###} {w:0.###} {h:0.###}");
    }
}
