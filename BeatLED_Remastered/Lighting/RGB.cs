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
    }
}
