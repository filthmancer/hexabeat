using Hexabeat.Core;

namespace Hexabeat.Web;

/// <summary>Where cells go in the board's drawing, whose unit is the distance from a cell's middle to its corners.</summary>
public static class HexShape
{
    private static readonly double Root3 = Math.Sqrt(3);

    public static double X(Hex cell) => Root3 * (cell.Q + cell.R / 2.0);
    public static double Y(Hex cell) => 1.5 * cell.R;

    /// <summary>The cell a point of the drawing is in, whether or not the grid reaches that far.</summary>
    public static Hex CellAt(double x, double y)
    {
        // Round to the nearest whole cell in all three hex directions, then fix up the one that rounded furthest.
        double r = y / 1.5, q = x / Root3 - r / 2, s = -q - r;
        double rq = Math.Round(q), rr = Math.Round(r), rs = Math.Round(s);
        double dq = Math.Abs(rq - q), dr = Math.Abs(rr - r), ds = Math.Abs(rs - s);
        if (dq > dr && dq > ds) rq = -rr - rs;
        else if (dr > ds) rr = -rq - rs;
        return new((int)rq, (int)rr);
    }

    /// <summary>
    /// Where a direction's node goes: the middle of the next cell that way, or if the grid ends there, the side of
    /// the cell itself, so it is never off the screen.
    /// </summary>
    public static (double X, double Y) Node(Hex cell, HexDir dir, bool atEdge)
    {
        var next = cell.Step(dir);
        double far = atEdge ? .5 : 1;
        return (X(cell) + far * (X(next) - X(cell)), Y(cell) + far * (Y(next) - Y(cell)));
    }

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
