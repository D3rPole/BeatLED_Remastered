using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection.Metadata.Ecma335;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Input;
using BeatLED.Beatsaber;

namespace BeatmapPlayer.Beatsaber.Parsing
{
    public class BsParser
    {
        public static bool IsValidHex(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return false;

            var hexPattern = @"^(0x)?[0-9a-fA-F]+$";
            return Regex.IsMatch(input, hexPattern);
        }
        // for reference: https://bsmg.wiki/mapping/map-format/info.html

        public static async Task<BeatmapInfo?> GetBeatmapInfo(string path)
        {
            string infoDatPath = Path.Combine(path, "Info.dat");
            if (File.Exists(infoDatPath) == false) return null;

            return ParseInfo(await File.ReadAllBytesAsync(infoDatPath), path);
        }

        /// <param name="json">Content of Info.dat.</param>
        /// <param name="path">Folder of the map.</param>
        public static BeatmapInfo? ParseInfo(byte[] json, string path)
        {
            string? version = ReadVersion(json);
            if (string.IsNullOrEmpty(version))
                return null;

            if (version[0] == '2')
            {
                var info = JsonSerializer.Deserialize<V2.Info>(json);
                return info?.ToBeatmapInfo(path);
            }
            if (version[0] == '4')
            {
                var info = JsonSerializer.Deserialize<V4.Info>(json);
                return info?.ToBeatmapInfo(path);
            }

            return null;
        }

        private static string? ReadVersion(ReadOnlySpan<byte> json)
        {
            var reader = new Utf8JsonReader(json);
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName &&
                    (reader.ValueTextEquals("_version") || reader.ValueTextEquals("version")))
                {
                    return reader.Read() && reader.TokenType == JsonTokenType.String
                        ? reader.GetString()
                        : null;
                }
            }

            return null;
        }

        private static async Task<string?> ReadVersionAsync(Stream stream)
        {
            byte[] buffer = new byte[4096];
            int bytesInBuffer = 0;
            var state = new JsonReaderState();
            bool expectingVersion = false;

            while (true)
            {
                if (bytesInBuffer == buffer.Length)
                    Array.Resize(ref buffer, checked(buffer.Length * 2));

                int bytesRead = await stream.ReadAsync(buffer.AsMemory(bytesInBuffer));
                bytesInBuffer += bytesRead;
                bool isFinalBlock = bytesRead == 0;
                var reader = new Utf8JsonReader(buffer.AsSpan(0, bytesInBuffer), isFinalBlock, state);
                string? version = null;
                bool foundVersion = false;

                while (reader.Read())
                {
                    if (expectingVersion)
                    {
                        if (reader.TokenType != JsonTokenType.String)
                            return null;

                        version = reader.GetString();
                        foundVersion = true;
                        break;
                    }

                    if (reader.TokenType == JsonTokenType.PropertyName &&
                        (reader.ValueTextEquals("_version") || reader.ValueTextEquals("version")))
                    {
                        expectingVersion = true;
                    }
                }

                int consumed = (int)reader.BytesConsumed;
                state = reader.CurrentState;

                if (foundVersion)
                    return version;
                if (isFinalBlock)
                    return null;

                int remaining = bytesInBuffer - consumed;
                buffer.AsSpan(consumed, remaining).CopyTo(buffer);
                bytesInBuffer = remaining;
            }
        }

        public async static Task<Difficulty> ParseDifficulty(string path, Difficulty difficulty)
        {
            try
            {
                if (File.Exists(path) == false) return null;
                using (FileStream fs = File.OpenRead(path))
                {
                    string? version = await ReadVersionAsync(fs);
                    if (string.IsNullOrEmpty(version))
                        return null;

                    fs.Position = 0;
                    switch (version[0])
                    {
                        case '2':
                            {
                                var diff = await JsonSerializer.DeserializeAsync<V2.Difficulty>(fs);
                                if (diff is null) return null;
                                return diff.ToDifficulty(difficulty);
                                break;
                            }
                        case '3':
                            {
                                var diff = await JsonSerializer.DeserializeAsync<V3.Difficulty>(fs);
                                if (diff is null) return null;
                                return diff.ToDifficulty(difficulty);
                                break;
                            }
                        case '4':
                            {
                                using Stream f = File.OpenRead(difficulty.LightShowFilePath);
                                var lightShow = await JsonSerializer.DeserializeAsync<V4.LightShow>(f);
                                if (lightShow is null) return null;
                                return lightShow.ToDifficulty(difficulty);
                                break;
                            }
                    }
                }
                return null;
            }
            catch (Exception e)
            {
                Console.WriteLine(e.ToString());
                return null;
            }

        }
    }
}
