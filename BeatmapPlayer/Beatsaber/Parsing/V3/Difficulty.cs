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

        public Beatsaber.Difficulty ToDifficulty(Beatsaber.Difficulty difficulty)
        {
            if (difficulty.BeatmapInfo is null)
                return null;

            List<BeatmapLightEvent> events = new();
            int i = 0;
            foreach (var e in basicBeatmapEvents)
            {
                BeatmapLightEvent lightEvent = new BeatmapLightEvent();
                lightEvent.Time = (long)(e.b * 1000 / (difficulty.BeatmapInfo.BPM / 60));
                lightEvent.Type = (BeatmapEventType)e.et;
                lightEvent.Value = e.i;
                lightEvent.FloatValue = e.f;
                if (e.customData is not null)
                {
                    if (e.customData.color is not null)
                    {
                        lightEvent.Color = new()
                        {
                            R = e.customData.color[0],
                            G = e.customData.color[1],
                            B = e.customData.color[2],
                            A = e.customData.color.Count() > 3 ? e.customData.color[3] : 1f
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
                            StartColor = new()
                            {
                                G = e.customData.lightGradient.startColor[1],
                                R = e.customData.lightGradient.startColor[0],
                                B = e.customData.lightGradient.startColor[2],
                                A = e.customData.lightGradient.startColor.Length > 3 ? e.customData.lightGradient.startColor[3] : 1f
                            },
                            EndColor = new()
                            {
                                R = e.customData.lightGradient.endColor[0],
                                G = e.customData.lightGradient.endColor[1],
                                B = e.customData.lightGradient.endColor[2],
                                A = e.customData.lightGradient.endColor.Length > 3 ? e.customData.lightGradient.endColor[3] : 1f
                            }
                        };
                    }
                }
                events.Add(lightEvent);
                i++;
            }
            difficulty.BeatmapLightEvents = events.ToArray();
            return difficulty;
        }
    }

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
        [JsonConverter(typeof(IntArrayConverter))]
        public int[]? lightID { get; set; }
        public float[]? color { get; set; }
        public Gradient? lightGradient { get; set; }
        public int? easing { get; set; }
        public string? lerpType { get; set; }
    }

    public class Gradient
    {
        public float duration { get; set; }
        public float[] startColor { get; set; }
        public float[] endColor { get; set; }
        public string? easing { get; set; }
        public string? lerpType { get; set; }
    }

    public class IntArrayConverter : JsonConverter<int[]>
    {
        public override int[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number)
                return new[] { reader.GetInt32() };

            if (reader.TokenType == JsonTokenType.StartArray)
            {
                var list = new List<int>();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    list.Add(reader.GetInt32());
                return list.ToArray();
            }

            throw new JsonException($"Unexpected token {reader.TokenType} for int[]");
        }

        public override void Write(Utf8JsonWriter writer, int[] value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var v in value)
                writer.WriteNumberValue(v);
            writer.WriteEndArray();
        }
    }
}