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

    /// <summary>A sound's border: a hexagon whose sides run in the shape of its wave.</summary>
    public static string Border(Wave wave) => wave switch
    {
        Wave.Saw => SawBorder(),
        _ => SineBorder(),
    };

    /// <summary>A drum's border. None has a tone's ripples or teeth, and app.css draws the bass drum's thicker.</summary>
    public static string Border(Drum drum) => drum switch
    {
        // Plain, with points along its sides for the jiggle to bend it at.
        Drum.Bass => Line(Enumerable.Range(0, 24).Select(i => Along(i / 4.0, BorderSize))) + "Z",
        // Two lines a side, one inside the other, like hands about to meet.
        Drum.Clap => string.Concat(Enumerable.Range(0, 6).SelectMany(side => new[] { BorderSize + .08, BorderSize - .12 }
            .Select(size => Line(new[] { .17, .5, .83 }.Select(part => Along(side + part, size)))))),
        // A tight zigzag, like the wires under a snare.
        Drum.Snare => Line(Enumerable.Range(0, 48).Select(i => Along(i / 8.0, BorderSize + (i % 2 == 0 ? .08 : -.08)))) + "Z",
        // Short strokes across the border, of no particular length.
        _ => string.Concat(Enumerable.Range(0, 30).Select(i =>
        {
            double reach = .05 + .11 * (i * 7 % 10) / 9;
            return Line(new[] { Along(i / 5.0, BorderSize - reach), Along(i / 5.0, BorderSize + reach) });
        })),
    };

    /// <summary>A guitar's border: three strings side by side, with <see cref="StringPoints"/> to a side for the jiggle to bend them at.</summary>
    public static string GuitarBorder() => string.Concat(new[] { .67, .79, .91 }
        .Select(size => Line(Enumerable.Range(0, 6 * StringPoints).Select(i => Along(i / (double)StringPoints, size))) + "Z"));

    /// <summary>The Guitar jiggle in index.html counts on this.</summary>
    private const int StringPoints = 8;

    /// <summary>What is in a cup: a wavy top with more than a cell's depth under it, to slide up and down behind the cell's outline.</summary>
    public const string Liquid = "M-1 0Q-.75 -.08 -.5 0T0 0T.5 0T1 0V2H-1Z";
    /// <summary>How far down the cell its top is when the cup is empty, and when it is full.</summary>
    public const double LiquidEmpty = 1.02, LiquidFull = -.9;

    private const double BorderSize = .8, BorderSwing = .09;

    /// <summary>Teeth that climb outwards going clockwise, then drop straight back in.</summary>
    private static string SawBorder()
    {
        const int teeth = 1;
        var points = Enumerable.Range(0, 6 * teeth).SelectMany(i => new[]
        {
            Along(i / (double)teeth, BorderSize - BorderSwing), Along((i + 1) / (double)teeth, BorderSize + BorderSwing),
        });
        return Line(points) + "Z";
    }

    /// <summary>Even ripples with an outward one on each corner, which rounds it.</summary>
    private static string SineBorder()
    {
        const int turns = 2;
        // Curves from halfway to halfway between points that swing out and in, bending at each. That only gets
        // half as far out and in as the points do.
        var points = Enumerable.Range(0, 6 * turns).Select(i => Along(i / (double)turns, BorderSize + (i % 2 == 0 ? 2 : -2) * BorderSwing)).ToArray();
        var halfway = points.Select((p, i) => ((p.X + points[(i + 1) % points.Length].X) / 2, (p.Y + points[(i + 1) % points.Length].Y) / 2)).ToArray();
        return $"M{Point(halfway[^1])}" + string.Concat(points.Select((p, i) => $"Q{Point(p)} {Point(halfway[i])}")) + "Z";
    }

    /// <summary>A point on a hexagon's outline, so many sides clockwise from the top corner.</summary>
    private static (double X, double Y) Along(double sides, double size)
    {
        int side = (int)sides;
        double part = sides - side, from = Math.PI / 3 * side - Math.PI / 2, to = from + Math.PI / 3;
        return (size * (Math.Cos(from) * (1 - part) + Math.Cos(to) * part), size * (Math.Sin(from) * (1 - part) + Math.Sin(to) * part));
    }

    private static string Line(IEnumerable<(double X, double Y)> points) => "M" + string.Join('L', points.Select(Point));

    private static string Point((double X, double Y) p) => FormattableString.Invariant($"{p.X:0.####},{p.Y:0.####}");

    /// <summary>The viewBox that just fits a grid with this many cells either side of the middle one, and rows above and below it.</summary>
    public static string ViewBox(int radius, int rows)
    {
        double w = Root3 * (2 * radius + 1) + .2, h = 3 * rows + 2.2;
        return FormattableString.Invariant($"{-w / 2:0.###} {-h / 2:0.###} {w:0.###} {h:0.###}");
    }
}
