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
        public event EventHandler OnColorsChanged;
        public List<ColorSpectrumLine> Colors { get; set; }
        
        public ColorSpectrum()
        {
            Colors = new List<ColorSpectrumLine>();
        }

        public void AddColor(float position, RGB color)
        {
            Colors.Add(new ColorSpectrumLine(position, color));
            Colors = Colors.OrderBy(c => c.Position).ToList();
            OnColorsChanged?.Invoke(this, EventArgs.Empty);
        }
        public void RemoveColorAtIndex(int poindexsition)
        {
            Colors.RemoveAt(poindexsition);
            OnColorsChanged?.Invoke(this, EventArgs.Empty);
        }
        public ColorSpectrumLine UpdateColorAtIndex(int index, float position, RGB color)
        {
            Colors[index].Position = position;
            Colors[index].Color = color;
            Colors = Colors.OrderBy(c => c.Position).ToList();
            OnColorsChanged?.Invoke(this, EventArgs.Empty);
            return Colors[index];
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
            return lower.Color.InterpolateSqrt(upper.Color, factor);
        }

        public ColorSpectrum Clone()
        {
            var clone = new ColorSpectrum();
            foreach (var colorLine in Colors)
            {
                clone.Colors.Add(new ColorSpectrumLine(colorLine.Position, colorLine.Color.Clone()));
            }
            return clone;
        }
    }
}
