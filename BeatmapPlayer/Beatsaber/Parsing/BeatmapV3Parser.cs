using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing
{
    class BeatmapV3Parser : IBeatmapParser
    {
        public BeatmapInfo? ParseInfo(JsonElement root, string path, string key, BeatmapInfo info)
        {
            throw new NotImplementedException(); // there is no Info v3
        }

        public Beatmap? ParseDifficulty(JsonElement root, string path, BeatmapInfo beatmapInfo)
        {
            Beatmap beatmap = new Beatmap();
            beatmap.BeatmapInfo = beatmapInfo;
            beatmap.Version = root.GetProperty("version").GetString();

            try
            {
                JsonElement eventsJson = root.GetProperty("basicBeatmapEvents");
                List<BeatmapLightEvent> beatmapLightEvents = new List<BeatmapLightEvent>();
                foreach (JsonElement lightEvent in eventsJson.EnumerateArray())
                {
                    try{
                    BeatmapLightEvent beatmapLightEvent = new BeatmapLightEvent();
                    beatmapLightEvent.Time = (long)(lightEvent.GetProperty("b").GetSingle() * 1000 / (beatmapInfo.BPM / 60));
                    beatmapLightEvent.Type = (BeatmapEventType)lightEvent.GetProperty("et").GetInt32();
                    beatmapLightEvent.Value = lightEvent.GetProperty("i").GetInt32();

                    if (lightEvent.TryGetProperty("f", out JsonElement floatValue))
                    {
                        beatmapLightEvent.FloatValue = floatValue.GetSingle();
                    }

                    if (lightEvent.TryGetProperty("customData", out JsonElement customData))
                    {
                        if (customData.TryGetProperty("color", out JsonElement colorElement))
                        {
                            beatmapLightEvent.Color = Color.ColorFromJsonArray(colorElement);
                            beatmap.IsChroma = true;
                        }
                        if (customData.TryGetProperty("lightID", out JsonElement lightIdsElement))
                        {
                            if (lightIdsElement.ValueKind == JsonValueKind.Array)
                            {
                                List<int> lightIdsList = new List<int>();
                                foreach (JsonElement element in lightIdsElement.EnumerateArray())
                                {
                                    if (element.TryGetInt32(out int lightId))
                                    {
                                        lightIdsList.Add(lightId);
                                    }
                                }
                                beatmapLightEvent.LightIds = lightIdsList.ToArray();
                            }
                        }
                    }

                    beatmapLightEvents.Add(beatmapLightEvent);
                    }
                    catch(Exception e)
                    {
                        Console.WriteLine(e.Message);
                    }
                }
                beatmap.BeatmapLightEvents = beatmapLightEvents.ToArray();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex.Message);
                return null;
            }

            return beatmap;
        }
    }
}
