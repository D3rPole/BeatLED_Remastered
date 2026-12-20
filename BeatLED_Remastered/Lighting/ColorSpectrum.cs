using BeatLED_Remastered.Configuration;
using Newtonsoft.Json;
using System.Collections.ObjectModel;
using System.Reactive.Linq;

namespace BeatLED_Remastered.Lighting
{
    public class ColorSpectrumLine
    {
        public ColorSpectrumLine(float position, RGB color)
        {
            Position = position;
            Color = color;
        }
        [EffectParameter]
        public float Position { get; set; }
        [EffectParameter]
        public RGB Color { get; set; }


    }
    public class ColorSpectrum
    {
        public event EventHandler OnColorsChanged;

        [EffectParameter]
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public ObservableCollection<ColorSpectrumLine> Colors
        {
            get { return field; }
            set
            {
                if (ReferenceEquals(field, value))
                    return;

                if (field is not null)
                    field.CollectionChanged -= Colors_CollectionChanged;

                field = value;
                field.CollectionChanged += Colors_CollectionChanged;
                OnColorsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public ColorSpectrum()
        {
            Colors = new();
        }

        private void Colors_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            OnColorsChanged?.Invoke(this, EventArgs.Empty);
        }

        public void AddColor(float position, RGB color)
        {
            Colors.Add(new ColorSpectrumLine(position, color));
            var sortedList = Colors.OrderBy(c => c.Position);
            Colors = new ObservableCollection<ColorSpectrumLine>(sortedList);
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
            var sortedList = Colors.OrderBy(c => c.Position);
            Colors = new ObservableCollection<ColorSpectrumLine>(sortedList);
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
