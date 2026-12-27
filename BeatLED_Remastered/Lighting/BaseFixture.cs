using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting
{
    public abstract class BaseFixture
    {
        public BaseFixture(int lampCount, BeatmapEventType type)
        {
            Type = type;
            Lamps = new Lamp[lampCount];
            for (int i = 0; i < lampCount; i++)
            {
                Lamps[i] = new Lamp(Type);
            }
        }
        public Lamp[] Lamps { get; set; }
        public BeatmapEventType Type { get; set; }
        public string Name { get; set; } = string.Empty;
        public EnvironmentType FixtureKind { get; set; } = EnvironmentType.Lights;
        public abstract void ApplyEvent(BeatmapLightEvent beatmapEvent);

        /// <summary>
        /// Applies a light event to the lamps it addresses, or to all lamps if it has no light ids. Maps count
        /// light ids from 1. Ids past the last lamp wrap around, so no event is lost if a map has more lights.
        /// </summary>
        protected void ApplyToLamps(BeatmapLightEvent beatmapEvent)
        {
            int count = Lamps.Length;
            for (int i = 0; i < count; i++)
            {
                if (beatmapEvent.LightIds is not { Length: > 0 } ids || ids.Any(id => ((id - 1) % count + count) % count == i))
                    Lamps[i].ApplyEvent(beatmapEvent);
            }
        }

        public void Render()
        {
            foreach (var lamp in Lamps)
            {
                lamp.Update();
            }
        }

        /// <summary>
        /// Color at a position along the fixture treated as a closed loop: any position is wrapped into
        /// 0..1 and the last lamp blends into the first, so a moving pattern wraps without a seam.
        /// </summary>
        public RGB GetColorAtLoopPosition(double position)
        {
            int count = Lamps.Length;
            double lampPosition = (position - Math.Floor(position)) * count;
            int index = (int)Math.Floor(lampPosition) % count;
            float blend = (float)(lampPosition - Math.Floor(lampPosition));
            RGB color = Lamps[index].Color;
            if (blend < 0.01f)
                return color;
            return color.InterpolateSqrt(Lamps[(index + 1) % count].Color, blend);
        }

        public RGB GetColorAtPosition(float position)
        {
            float lampPos = position * (Lamps.Count() - 1);
            int closestIndex = (int)Math.Round(lampPos);
            float distance = lampPos - closestIndex;

            position = Math.Clamp(position, 0f, 1f);RGB closestColor = Lamps[closestIndex].Color;
            if (Math.Abs(distance) < 0.01 || (closestIndex >= Lamps.Count() - 1 && distance > 0) || (closestIndex < 0 && distance < 0))
                return closestColor;

            if (distance < 0)
                return closestColor.InterpolateSqrt(Lamps[closestIndex - 1].Color, -distance);
            else
                return closestColor.InterpolateSqrt(Lamps[closestIndex + 1].Color, distance);
        }
    }
}
