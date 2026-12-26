using BeatmapPlayer.Beatsaber.Parsing.V4;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing.V3
{
    internal class Difficulty
    {
        public string version { get; set; }
        public BasicEvent[] basicBeatmapEvents { get; set; }
        public EventBoxGroup[]? lightColorEventBoxGroups { get; set; } // only counted

        public Beatsaber.Difficulty ToDifficulty(Beatsaber.Difficulty difficulty)
        {
            if (difficulty.BeatmapInfo is null)
                return null;

            List<BeatmapLightEvent> events = new();
            int i = 0;
            foreach (var e in basicBeatmapEvents ?? [])
            {
                BeatmapLightEvent lightEvent = new BeatmapLightEvent();
                lightEvent.Time = (long)(e.b * 1000 / (difficulty.BeatmapInfo.BPM / 60));
                lightEvent.Type = (BeatmapEventType)e.et;
                lightEvent.Value = e.i;
                lightEvent.FloatValue = e.f;
                if (e.customData is not null)
                {
                    if (e.customData.color is { Length: >= 3 })
                    {
                        lightEvent.Color = new()
                        {
                            R = e.customData.color[0],
                            G = e.customData.color[1],
                            B = e.customData.color[2],
                            A = e.customData.color.Length > 3 ? e.customData.color[3] : 1f
                        };
                        difficulty.IsChroma = true;
                    }
                    if (e.customData.lightID is { Length: > 0 })
                    {
                        lightEvent.LightIds = e.customData.lightID;
                        difficulty.IsChroma = true;
                    }
                    if (e.customData.lightGradient is not null)
                    {
                        difficulty.IsChroma = true;
                        lightEvent.Gradient = new()
                        {
                            Duration = (long)(e.customData.lightGradient.duration * 1000 / (difficulty.BeatmapInfo.BPM / 60)),
                            Easing = e.customData.lightGradient.easing ?? "easeLinear",
                            LerpType = e.customData.lightGradient.lerpType ?? "RGB",
                            StartColor = CreateColor(e.customData.lightGradient.startColor),
                            EndColor = CreateColor(e.customData.lightGradient.endColor)
                        };
                    }
                }
                events.Add(lightEvent);
                i++;
            }
            difficulty.BeatmapLightEvents = events.ToArray();
            difficulty.GroupLightEvents = lightColorEventBoxGroups?.Length ?? 0;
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

    /// <summary>Without its content, which the parser skips.</summary>
    public class EventBoxGroup { }

    public class BasicEvent
    {
        public float b { get; set; } // Beat
        public int et { get; set; } // Type
        public int i { get; set; } // Value
        public float f { get; set; } // float value
        public CustomData? customData { get; set; }

    }

    public class CustomData
    {
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.IntArrayConverter))]
        public int[]? lightID { get; set; }
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.FloatArrayConverter))]
        public float[]? color { get; set; }
        public Gradient? lightGradient { get; set; }
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.NullableIntConverter))]
        public int? easing { get; set; }
        public string? lerpType { get; set; }
    }

    public class Gradient
    {
        public float duration { get; set; }
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.FloatArrayConverter))]
        public float[] startColor { get; set; }
        [JsonConverter(typeof(global::BeatmapPlayer.Beatsaber.Parsing.FloatArrayConverter))]
        public float[] endColor { get; set; }
        public string? easing { get; set; }
        public string? lerpType { get; set; }
    }

}