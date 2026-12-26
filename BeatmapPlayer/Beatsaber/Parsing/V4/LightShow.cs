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
    public EventBoxGroup[]? eventBoxGroups { get; set; } // only counted

    public Difficulty ToDifficulty(Difficulty difficulty)
    {
        if (difficulty.BeatmapInfo is null)
            return null;

        List<BeatmapLightEvent> events = new();
        int i = 0;
        foreach (var e in basicEvents ?? [])
        {
            BeatmapLightEvent lightEvent = new BeatmapLightEvent();
            lightEvent.Time = (long)(e.b * 1000 / (difficulty.BeatmapInfo.BPM / 60));
            if (e.i >= (basicEventsData?.Length ?? 0))
                continue;
            EventData eventData = basicEventsData[e.i];
            lightEvent.Type = (BeatmapEventType)eventData.t;
            lightEvent.Value = eventData.i;
            lightEvent.FloatValue = eventData.f;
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
        difficulty.GroupLightEvents = eventBoxGroups?.Count(group => group.t == EventBoxGroup.Color) ?? 0;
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
public class EventBoxGroup
{
    public const int Color = 1;
    public int t { get; set; } // type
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