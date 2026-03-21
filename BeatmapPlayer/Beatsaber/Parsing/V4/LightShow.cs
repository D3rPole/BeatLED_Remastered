using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing.V4;

public class LightShow
{
    public string version { get; set; }
    public BasicEvent[] basicEvents { get; set; }
    public EventData[] basicEventsData { get; set; }
    //public BoostEvent[] colorBoostEvents { get; set; }
    //public BoostData[] colorBoostEventsData { get; set; }

    public Difficulty ToDifficulty(Difficulty difficulty)
    {
        if (difficulty.BeatmapInfo is null)
            return null;
        difficulty.BeatmapLightEvents = new BeatmapLightEvent[basicEvents.Length];

        int i = 0;
        foreach (var e in basicEvents)
        {
            BeatmapLightEvent lightEvent = new BeatmapLightEvent();
            lightEvent.Time = (long)(e.b * (difficulty.BeatmapInfo.BPM / 60));
            EventData eventData = basicEventsData.FirstOrDefault(d => d.i == e.i, null);
            if (eventData is null)
                continue;
            lightEvent.FloatValue = eventData.f;
            lightEvent.Type = (BeatmapEventType)eventData.t;
            lightEvent.Action = (BeatmapEventAction)eventData.i;
            /*if (e.customData is not null)
            {
                if (e.customData.color is not null)
                {
                    lightEvent.Color = new()
                    {
                        R = e.customData.color[0],
                        G = e.customData.color[1],
                        B = e.customData.color[2],
                        A = e.customData.color[3]
                    };
                    difficulty.IsChroma = true;
                }
                if(e.customData.lightID is not null)
                {
                    lightEvent.LightIds = e.customData.lightID;
                }
            }*/
            difficulty.BeatmapLightEvents[i] = lightEvent;
            i++;
        }

        return difficulty;
    }
}

public class BasicEvent
{
    public float b { get; set; } // beat
    public int i { get; set; } // data index
    public CustomData customData { get; set; }
}

public class EventData
{
    public int t { get; set; } // type
    public int i { get; set; } // value
    public float f { get; set; } // float value
}
public class BoostEvent
{
    public float b { get; set; } // beat
    public float i { get; set; } // data index
}

public class BoostData
{
    public float b { get; set; } // boost
}

public class CustomData
{
    [JsonConverter(typeof(IntArrayConverter))]
    public int[]? lightID { get; set; }
    public float[]? color { get; set; }
    public int? easing { get; set; }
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
