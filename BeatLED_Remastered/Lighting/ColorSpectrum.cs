namespace BeatLED_Remastered.Lighting
{
    public class ColorSpectrumLine
    {
        public ColorSpectrumLine(float position, RGB color)
        {
            Position = position;
            Color = color;
        }
        public float Position { get; set; }
        public RGB Color { get; set; }
    }
    public class ColorSpectrum
    {
        public List<ColorSpectrumLine> Colors { get; set; }
        public ColorSpectrum()
        {
            Colors = new List<ColorSpectrumLine>();
        }

        public RGB GetColorAtPosition(float position)
        {
            if (Colors.Count == 0)
                return new RGB(0, 0, 0);
            if(Colors.Count == 1)
                return Colors[0].Color;
            ColorSpectrumLine lower = Colors[0];
            ColorSpectrumLine upper = Colors[Colors.Count - 1];
            foreach (var colorLine in Colors)
            {
                if (colorLine.Position <= position && colorLine.Position >= lower.Position)
                {
                    lower = colorLine;
                }
                if (colorLine.Position >= position && colorLine.Position <= upper.Position)
                {
                    upper = colorLine;
                }
            }
            if (lower == upper)
                return lower.Color;
            float range = upper.Position - lower.Position;
            float factor = (position - lower.Position) / range;
            return lower.Color.Interpolate(upper.Color, factor);
        }

    }
}
