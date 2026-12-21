using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.Beatmap;

public static class FixtureMappingRenderer
{
    public static void Render(
        byte[] buffer,
        int ledCount,
        int rangeStart,
        int rangeEnd,
        BaseFixtureMapping mapping,
        IEnumerable<BaseFixture> fixtures,
        BeatmapService beatmapService)
    {
        int length = mapping.Length;
        if (length <= 0)
            return;

        int start = Math.Max(Math.Max(rangeStart, mapping.StartIndex), 0);
        int end = Math.Min(Math.Min(rangeEnd, mapping.EndIndex), Math.Min(ledCount, buffer.Length / 3));
        if (start >= end)
            return;

        foreach (var fixture in fixtures)
        {
            if (fixture.Type != mapping.beatmapEventType || fixture.Lamps.Length == 0)
                continue;

            mapping.PrepareFrame(fixture, beatmapService);
            for (int i = start; i < end; i++)
            {
                double position = (i - mapping.StartIndex + 0.5) / length;
                var color = mapping.GetColor(fixture, TransformPosition(mapping, position));
                if (color is null)
                    continue;

                int bufferIndex = i * 3;
                buffer[bufferIndex] = (byte)Math.Min(255, buffer[bufferIndex] + color.R);
                buffer[bufferIndex + 1] = (byte)Math.Min(255, buffer[bufferIndex + 1] + color.G);
                buffer[bufferIndex + 2] = (byte)Math.Min(255, buffer[bufferIndex + 2] + color.B);
            }
        }
    }

    private static double TransformPosition(BaseFixtureMapping mapping, double position)
    {
        if (mapping.Mirror)
            position = 1 - Math.Abs(2 * position - 1);
        if (mapping.Reverse)
            position = 1 - position;
        return position;
    }
}
