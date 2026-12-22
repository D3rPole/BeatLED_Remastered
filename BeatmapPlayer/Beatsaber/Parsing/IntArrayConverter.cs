using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeatmapPlayer.Beatsaber.Parsing;

public sealed class IntArrayConverter : JsonConverter<int[]>
{
    public override int[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using JsonDocument document = JsonDocument.ParseValue(ref reader);
        JsonElement value = document.RootElement;

        if (value.ValueKind == JsonValueKind.Array)
            return value.EnumerateArray().Select(ReadIntegerOrNull).Where(number => number.HasValue).Select(number => number!.Value).ToArray();

        int? scalar = ReadIntegerOrNull(value);
        return scalar.HasValue ? [scalar.Value] : [];
    }

    public override void Write(Utf8JsonWriter writer, int[] value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (int item in value)
            writer.WriteNumberValue(item);
        writer.WriteEndArray();
    }

    private static int? ReadIntegerOrNull(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number))
            return number;

        if (value.ValueKind == JsonValueKind.String &&
            int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }

        return null;
    }
}
