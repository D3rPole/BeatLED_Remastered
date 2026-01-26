using MudBlazor.Utilities;

namespace BeatLED_Remastered.Lighting
{
    public class RGB
    {
        public byte R;
        public byte G;
        public byte B;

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
