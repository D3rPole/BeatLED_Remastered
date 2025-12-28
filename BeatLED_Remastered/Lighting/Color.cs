namespace BeatLED_Remastered.Lighting
{
    public class Color
    {
        public static void FillRGBfromHSV(float h, float s, float v, byte[] bytes, int position)
        {
            // 1. Force Hue into 0-360 range (handles negative or >360 values)
            float hue = h % 360f;
            if (hue < 0) hue += 360f;

            // 2. Clamp S and V
            s = Math.Clamp(s, 0f, 1f);
            v = Math.Clamp(v, 0f, 1f);

            float r, g, b;

            if (s <= 0)
            {
                r = g = b = v;
            }
            else
            {
                float sectorPos = hue / 60f;
                int sectorNumber = (int)Math.Floor(sectorPos);
                float fractionalSector = sectorPos - sectorNumber;

                float p = v * (1f - s);
                float q = v * (1f - (s * fractionalSector));
                float t = v * (1f - (s * (1f - fractionalSector)));

                switch (sectorNumber)
                {
                    case 0: r = v; g = t; b = p; break;
                    case 1: r = q; g = v; b = p; break;
                    case 2: r = p; g = v; b = t; break;
                    case 3: r = p; g = q; b = v; break;
                    case 4: r = t; g = p; b = v; break;
                    default: r = v; g = p; b = q; break; // Case 5 and fallback
                }
            }

            // 3. Rounding during byte conversion (prevents off-by-one errors)
            bytes[position] = (byte)Math.Clamp(r * 255f + 0.5f, 0, 255);
            bytes[position + 1] = (byte)Math.Clamp(g * 255f + 0.5f, 0, 255);
            bytes[position + 2] = (byte)Math.Clamp(b * 255f + 0.5f, 0, 255);
        }
    }
}
