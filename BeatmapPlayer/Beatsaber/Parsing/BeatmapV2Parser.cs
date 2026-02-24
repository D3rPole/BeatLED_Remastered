using System.Text.Json;

namespace BeatmapPlayer.Beatsaber.Parsing
{
    internal class BeatmapV2Parser
    {
        public static BeatmapInfo? GetBeatmapInfoV200(JsonElement root, string path, string key, BeatmapInfo info)
        {
            try
            {
                info.Key = key;
                info.Title = root.GetProperty("_songName").GetString();
                info.Artist = root.GetProperty("_songAuthorName").GetString();
                info.Mapper = root.GetProperty("_levelAuthorName").GetString();
                info.BPM = root.GetProperty("_beatsPerMinute").GetSingle();
                info.AudioFilePath = path + "/" + root.GetProperty("_songFilename").GetString();
                info.BeatmapPath = path;

                JsonElement diffSets = root.GetProperty("_difficultyBeatmapSets");

                List<DifficultyInfo> difficulties = new();

                if (root.TryGetProperty("_coverImageFilename", out JsonElement coverImg))
                {
                    string? coverPath = coverImg.GetString();
                    if (coverPath != null)
                    {
                        info.ThumbnailPath = path + "/" + coverPath;
                    }
                }

                if (root.TryGetProperty("_environmentName", out JsonElement environment))
                {
                    info.EnvironmentName = environment.GetString();
                }

                if (root.TryGetProperty("_environmentNames", out JsonElement environments))
                {
                    if (environments.GetArrayLength() > 1)
                    {
                        info.EnvironmentName = environments[0].GetString();
                    }
                }

                if (root.TryGetProperty("_songTimeOffset", out JsonElement timeOffsetElement))
                {
                    info.SongTimeOffset = (long)(timeOffsetElement.GetDouble() * 1000); // convert to ms
                }

                if (diffSets.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement diffs in diffSets.EnumerateArray())
                    {
                        string setName = diffs.GetProperty("_beatmapCharacteristicName").GetString();
                        JsonElement diffArr = diffs.GetProperty("_difficultyBeatmaps");
                        if(diffArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (JsonElement diff in diffArr.EnumerateArray())
                            {
                                DifficultyInfo difficultyInfo = new DifficultyInfo();
                                difficultyInfo.DifficultyPath = path + "/" + diff.GetProperty("_beatmapFilename").GetString();
                                difficultyInfo.Name = setName + " " + diff.GetProperty("_difficulty").GetString();
                                difficultyInfo.BeatmapInfo = info;
                                difficulties.Add(difficultyInfo);
                            }
                        }
                    }
                }

                info.Difficulties = difficulties;
            }
            catch (Exception ex) {
                return null;
            }

            return info;
        }
        /*public static BeatmapInfo? GetBeatmapInfoV210(JsonElement root, string path)
        {
            BeatmapInfo? info = GetBeatmapInfoV200(root, path);
            if(info == null) { return null; }
            if (root.TryGetProperty("_colorSchemes", out JsonElement colorSchemes))
            {
                if (colorSchemes.GetProperty("useOverride").GetBoolean())
                {
                    void AssignColor(string propertyName, Action<Color?> setColorAction)
                    {
                        if (colorSchemes.TryGetProperty(propertyName, out JsonElement colorElement))
                        {
                            Color? color = Color.ColorFromV2(colorElement);
                            if (color != null)
                            {
                                setColorAction(color);
                            }
                        }
                    }

                    AssignColor("environmentColor0", color => info.Color0 = color);
                    AssignColor("environmentColor1", color => info.Color1 = color);
                    AssignColor("environmentColor0Boost", color => info.Color0Boost = color);
                    AssignColor("environmentColor1Boost", color => info.Color1Boost = color);
                }
            }
            return info;
        }*/

        public static Beatmap? ParseDifficulty(JsonElement root, string path, BeatmapInfo beatmapInfo)
        {
            Beatmap? beatmap = new Beatmap();
            beatmap.BeatmapInfo = beatmapInfo;
            if (root.TryGetProperty("_version", out JsonElement version))
            {
                beatmap.Version = version.GetString();
            }
            else
            {
                beatmap.Version = "2.0.0";
            }
            try
            {
                List<BeatmapLightEvent> beatmapLightEvents = new List<BeatmapLightEvent>();
                JsonElement events = root.GetProperty("_events");
                foreach (JsonElement lightEvent in events.EnumerateArray()) { 
                    BeatmapLightEvent beatmapLightEvent = new BeatmapLightEvent();
                    beatmapLightEvent.Time = (long)(lightEvent.GetProperty("_time").GetSingle() * 1000 / (beatmapInfo.BPM / 60));
                    beatmapLightEvent.Type = (BeatmapEventType)lightEvent.GetProperty("_type").GetInt32();
                    beatmapLightEvent.Value = lightEvent.GetProperty("_value").GetInt32();

                    if (lightEvent.TryGetProperty("_floatValue", out JsonElement floatValue))
                    {
                        beatmapLightEvent.FloatValue = floatValue.GetSingle();
                    }

                    if (lightEvent.TryGetProperty("_customData", out JsonElement customData))
                    {
                        if(customData.TryGetProperty("_color", out JsonElement colorElement))
                        {
                            beatmapLightEvent.Color = Color.ColorFromJsonArray(colorElement);
                            beatmap.IsChroma = true;
                        }
                        if (customData.TryGetProperty("_lightGradient", out JsonElement lightGriadientElement))
                        {
                            Gradient gradient = new Gradient();
                            gradient.Duration = (long)(lightGriadientElement.GetProperty("_duration").GetSingle() * 1000 / (beatmapInfo.BPM / 60));
                            gradient.StartColor = Color.ColorFromJsonArray(lightGriadientElement.GetProperty("_startColor"));
                            gradient.EndColor = Color.ColorFromJsonArray(lightGriadientElement.GetProperty("_endColor"));
                            beatmapLightEvent.Gradient = gradient;
                            beatmap.IsChroma = true;
                        }

                        if (customData.TryGetProperty("_lightID", out JsonElement lightIdsElement))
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
                beatmap.BeatmapLightEvents = beatmapLightEvents.ToArray();

            }catch (Exception e) { return null; }
            return beatmap;
        }
    }
}
