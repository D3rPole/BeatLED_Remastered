using BeatLED_Remastered.Configuration;
using MudBlazor.Utilities;

namespace BeatLED_Remastered.Lighting
{
    public class RGB
    {
        [EffectParameter]
        public byte R { get; set; }
        [EffectParameter]
        public byte G { get; set; }
        [EffectParameter]
        public byte B { get; set; }

        public RGB(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }
        public RGB()
        {
            R = 0;
            G = 0;
            B = 0;
        }

        public RGB Interpolate(RGB other, float factor)
        {
            byte r = (byte)(R + (other.R - R) * factor);
            byte g = (byte)(G + (other.G - G) * factor);
            byte b = (byte)(B + (other.B - B) * factor);
            return new RGB(r, g, b);
        }

        public RGB InterpolateSqrt(RGB other, float factor)
        {
            byte r = (byte)(Math.Sqrt(R * R + (other.R * other.R - R * R) * factor));
            byte g = (byte)(Math.Sqrt(G * G + (other.G * other.G - G * G) * factor));
            byte b = (byte)(Math.Sqrt(B * B + (other.B * other.B - B * B) * factor));
            return new RGB(r, g, b);
        }



        public static RGB FromMudColor(MudColor mudColor)
        {
            return new RGB(mudColor.R, mudColor.G, mudColor.B);
        }

        public MudColor ToMudColor()
        {
            return new MudColor(R, G, B,(byte)255);
        }

        public string ToHex()
        {
            return $"#{Convert.ToHexString([R, G, B])}";
        }

        public RGB Clone()
        {
            return new RGB(R, G, B);
        }
    }
}
