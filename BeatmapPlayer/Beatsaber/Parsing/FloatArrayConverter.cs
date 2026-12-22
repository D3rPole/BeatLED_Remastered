using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeatmapPlayer.Beatsaber.Parsing;

public sealed class FloatArrayConverter : JsonConverter<float[]>
{
    public override float[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return null;

        using JsonDocument document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException($"Expected an array for {nameof(Single)} values.");

        return document.RootElement.EnumerateArray()
            .Select(ReadValueOrDefault)
            .ToArray();
    }

    public override void Write(Utf8JsonWriter writer, float[] value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (float component in value)
            writer.WriteNumberValue(component);
        writer.WriteEndArray();
    }

    private static float ReadValueOrDefault(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetSingle(out float number) && float.IsFinite(number))
            return number;

        if (element.ValueKind == JsonValueKind.String &&
            float.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) &&
            float.IsFinite(number))
        {
            return number;
        }

        return 0f;
    }
}
