using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing.V2
{
    internal class Difficulty
    {
        public string _version { get; set; }
        public Event[] _events { get; set; }

        public Beatsaber.Difficulty ToDifficulty(Beatsaber.Difficulty difficulty)
        {
            if (difficulty.BeatmapInfo is null)
                return null;

            List<BeatmapLightEvent> events = new();
            int i = 0;
            foreach (var e in _events ?? [])
            {
                BeatmapLightEvent lightEvent = new BeatmapLightEvent();
                lightEvent.Time = (long)(e._time * 1000 / (difficulty.BeatmapInfo.BPM / 60));
                lightEvent.Type = (BeatmapEventType)e._type;
                lightEvent.Value = e._value;
                lightEvent.FloatValue = e._floatvalue;
                if (e._customData is not null)
                {
                    if (e._customData._color is { Length: >= 3 })
                    {
                        lightEvent.Color = new()
                        {
                            R = e._customData._color[0],
                            G = e._customData._color[1],
                            B = e._customData._color[2],
                            A = e._customData._color.Length > 3 ? e._customData._color[3] : 1f
                        };
                        difficulty.IsChroma = true;
                    }
                    if (e._customData._lightID is { Length: > 0 })
                    {
                        lightEvent.LightIds = e._customData._lightID;
                        difficulty.IsChroma = true;
                    }
                    if (e._customData._lightGradient is not null)
                    {
                        difficulty.IsChroma = true;
                        lightEvent.Gradient = new()
                        {
                            Duration = (long)(e._customData._lightGradient._duration * 1000 / (difficulty.BeatmapInfo.BPM / 60)),
                            Easing = e._customData._lightGradient._easing ?? "easeLinear",
                            LerpType = e._customData._lightGradient._lerpType ?? "RGB",
                            StartColor = CreateColor(e._customData._lightGradient._startColor),
                            EndColor = CreateColor(e._customData._lightGradient._endColor)
                        };
                    }
                }
                events.Add(lightEvent);
                i++;
            }
            difficulty.BeatmapLightEvents = events.ToArray();
            return difficulty;
        }

        private static global::BeatmapPlayer.Beatsaber.Color CreateColor(float[]? components) => components is { Length: >= 3 }
            ? new global::BeatmapPlayer.Beatsaber.Color
            {
                R = components[0],
                G = components[1],
                B = components[2],
                A = components.Length > 3 ? components[3] : 1f
            }
            : new global::BeatmapPlayer.Beatsaber.Color();
    }

    public class Event
    {
        public float _time { get; set; }
        public int _type { get; set; }
        public int _value { get; set; }
        public float? _floatvalue { get; set; }
        public DiffCustomData? _customData { get; set; }
    }

    public class DiffCustomData
    {
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.IntArrayConverter))]
        public int[]? _lightID { get; set; }
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.FloatArrayConverter))]
        public float[]? _color { get; set; }
        public Gradient? _lightGradient { get; set; }
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.NullableIntConverter))]
        public int? _easing { get; set; }
        public string? _lerpType { get; set; }
    }

    public class Gradient
    {
        public float _duration { get; set; }
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.FloatArrayConverter))]
        public float[] _startColor { get; set; }
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.FloatArrayConverter))]
        public float[] _endColor { get; set; }
        public string? _easing { get; set; }
        public string? _lerpType { get; set; }
    }

}
