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
        public RGB(float r, float g, float b)
        {
            R = (byte)(r * 255);
            G = (byte)(g * 255);
            B = (byte)(b * 255);
        }
        public RGB()
        {
            R = 0;
            G = 0;
            B = 0;
        }

        public void operator +=(RGB other)
        {
            R = (byte)Math.Max(0, Math.Min(255, R + other.R));
            G = (byte)Math.Max(0, Math.Min(255, G + other.G));
            B = (byte)Math.Max(0, Math.Min(255, B + other.B));
        }

        public static RGB operator *(RGB rgb,float factor)
        {
            byte r = (byte)(rgb.R * factor);
            byte g = (byte)(rgb.G * factor);
            byte b = (byte)(rgb.B * factor);
            return new RGB(r, g, b);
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

        public void WriteToBuffer(byte[] buffer, int position)
        {
            buffer[position] = R;
            buffer[position + 1] = G;
            buffer[position + 2] = B;
        }

        public static RGB FromMudColor(MudColor mudColor)
        {
            return new RGB(mudColor.R, mudColor.G, mudColor.B);
        }

        public static RGB? FromBeatSaberColor(BeatmapPlayer.Beatsaber.Color? color)
        {
            if (color is null)
                return null;
            return new RGB(color.R, color.G, color.B);
        }

        public MudColor ToMudColor()
        {
            return new MudColor(R, G, B, (byte)255);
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
