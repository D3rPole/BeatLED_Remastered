using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber
{
    public struct Color
    {
        private float r;
        private float g;
        private float b;
        private float a;

        public float R
        {
            get { return r; }
            set { r = Clamp(value); }
        }
        public float G
        {
            get { return g; }
            set { g = Clamp(value); }
        }
        public float B
        {
            get { return b; }
            set { b = Clamp(value); }
        }
        public float A
        {
            get { return a; }
            set { a = Clamp(value); }
        }
        private float Clamp(float value)
        {
            if (value < 0) return 0;
            if (value > 1) return 1;
            return value;
        }

        public Color(float r, float g, float b) { 
            R = r;
            G = g; 
            B = b;
            A = 1.0f;
        }
        public Color(float r, float g, float b, float a)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        public Color() { }

        public void SetValues(Color color)
        {
            R = color.R;
            G = color.G;
            B = color.B;
            A = color.A;
        }

        public static Color ColorFromJsonArray(JsonElement color)
        {
            Color returnColor = new();
            try
            {
                if (color.ValueKind == JsonValueKind.Array && color.GetArrayLength() >= 3)
                {
                    returnColor.R = color[0].ValueKind == JsonValueKind.Number ? color[0].GetSingle() : 0.0f;
                    returnColor.G = color[1].ValueKind == JsonValueKind.Number ? color[1].GetSingle() : 0.0f;
                    returnColor.B = color[2].ValueKind == JsonValueKind.Number ? color[2].GetSingle() : 0.0f;

                    if (color.GetArrayLength() > 3)
                    {
                        returnColor.A = color[3].ValueKind == JsonValueKind.Number ? color[3].GetSingle() : 0.0f;
                    }
                    else
                    {
                        returnColor.A = 1.0f;
                    }
                }
                else
                {
                    return new();
                    //return null;
                }
            }
            catch (Exception)
            {
                //return null;
            }
            return returnColor;
        }

        public static Color operator *(Color color, float multiplier) {
            float newR = color.R * multiplier;// + Math.Max(0, multiplier - 1);
            float newG = color.G * multiplier;// + Math.Max(0, multiplier - 1);
            float newB = color.B * multiplier;// + Math.Max(0, multiplier - 1);
            return new Color(newR,newG,newB);
        }

        public static Color operator +(Color colorA, Color colorB) { 
            return new Color(colorA.R + colorB.R, colorA.G + colorB.G, colorA.B + colorB.B, colorA.A + colorB.A);
        }

        public static Color Interpolate(Color colorA, Color colorB, float x, string easing) {
            return easing switch {
                "EaseLinear" => colorA * Easing.EaseLinear(1.0f - x) + colorB * Easing.EaseLinear(x),
                 _ => new Color()
            };
        }

        public void Multiply(float factor)
        {
            R = R * factor;
            G = G * factor;
            B = B * factor;
        }

        public override string ToString()
        {
            return "[(Color) R: " + R + " | G: " + G + " | B: " + B + " | A: " + A +" ]";
        }
    }
}
