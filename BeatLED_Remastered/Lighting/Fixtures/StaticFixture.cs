using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting.Fixtures
{
    public class StaticFixture : IFixture
    {
        public Lamp[] Lamps { get; set; }
        public BeatmapEventType Type { get; set; }
        public StaticFixture(int lampCount, BeatmapEventType type)
        {
            Type = type;
            Lamps = new Lamp[lampCount];
            for (int i = 0; i < lampCount; i++)
            {
                Lamps[i] = new Lamp(Type, i);
            }
        }

        public void ApplyEvent(BeatmapLightEvent beatmapEvent)
        {
            foreach (var lamp in Lamps)
            {
                lamp.ApplyEvent(beatmapEvent);
            }
        }

        public void Render()
        {
            foreach (var lamp in Lamps)
            {
                lamp.Update();
            }
        }

        public RGB GetColorAtPosition(float position)
        {
            float lampPos = position * (Lamps.Count() - 1);
            int closestIndex = (int)Math.Round(lampPos);
            float distance = lampPos - closestIndex;

            RGB closestColor = Lamps[closestIndex].Color;
            if (Math.Abs(distance) < 0.01 || (closestIndex >= Lamps.Count() - 1 && distance > 0) || (closestIndex < 0 && distance < 0))
                return closestColor;

            if (distance < 0)
                return closestColor.InterpolateSqrt(Lamps[closestIndex - 1].Color, -distance);
            else
                return closestColor.InterpolateSqrt(Lamps[closestIndex + 1].Color, distance);

        }
    }
}
