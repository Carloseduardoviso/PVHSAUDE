using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Fingerprint estavel para reentregas equivalentes, independentemente de
/// espacos e da ordem das propriedades JSON. Arrays mantem a ordem original.
/// Propriedades duplicadas sao rejeitadas (inclusive em objetos aninhados).
/// Nenhum dado pessoal e emitido para logs.
/// </summary>
internal static class AsaasWebhookFingerprint
{
    internal static string Calculate(JsonElement root)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
        {
            WriteCanonical(writer, root, 0);
            writer.Flush();
        }
        if (buffer.WrittenCount > 32768)
            throw new ArgumentException("Payload de webhook excede limite.");
        return Convert.ToHexString(SHA256.HashData(buffer.WrittenSpan));
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element, int depth)
    {
        if (depth > 32)
            throw new ArgumentException("Profundidade JSON excede limite.");

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                var properties = new List<JsonProperty>();
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name))
                        throw new ArgumentException("JSON contem propriedade duplicada.");
                    properties.Add(property);
                }
                properties.Sort((a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
                writer.WriteStartObject();
                foreach (var property in properties)
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value, depth + 1);
                }
                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                    WriteCanonical(writer, item, depth + 1);
                writer.WriteEndArray();
                break;

            case JsonValueKind.Undefined:
                throw new ArgumentException("JSON invalido.");

            default:
                element.WriteTo(writer);
                break;
        }
    }
}
