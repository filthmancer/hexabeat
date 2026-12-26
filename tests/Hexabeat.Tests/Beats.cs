using Hexabeat.Core;

namespace Hexabeat.Tests;

internal static class Beats
{
    /// <summary>Takes a beat of 1/8, for tests where nothing happens part way through one, as a frame numbered in beats.</summary>
    public static Frame AdvanceBeat(this World world)
    {
        var first = world.Advance();
        var last = first;
        while (world.MidBeat) last = world.Advance();
        return first with
        {
            Step = first.Step / World.StepsPerBeat,
            Cups = first.Cups.ToDictionary(c => c.Key, c => new CupBeat(c.Value.Level, last.Cups[c.Key].End)),
        };
    }
}
