namespace Hexabeat.Core;

/// <summary>The six ways out of a hex with a point at the top, clockwise from east (y points down).</summary>
public enum HexDir { E, SE, SW, W, NW, NE }

/// <summary>A cell of the grid in axial coordinates: Q runs east, R runs south-east.</summary>
public readonly record struct Hex(int Q, int R)
{
    public Hex Step(HexDir d) => d switch
    {
        HexDir.E => new(Q + 1, R),
        HexDir.SE => new(Q, R + 1),
        HexDir.SW => new(Q - 1, R + 1),
        HexDir.W => new(Q - 1, R),
        HexDir.NW => new(Q, R - 1),
        _ => new(Q + 1, R - 1),
    };

    /// <summary>Steps from the middle of the grid.</summary>
    public int Ring => (Math.Abs(Q) + Math.Abs(R) + Math.Abs(Q + R)) / 2;
}

public static class HexDirExtensions
{
    public static HexDir Clockwise(this HexDir d) => (HexDir)(((int)d + 1) % 6);

    /// <summary>Degrees clockwise from east.</summary>
    public static int Angle(this HexDir d) => (int)d * 60;
}
