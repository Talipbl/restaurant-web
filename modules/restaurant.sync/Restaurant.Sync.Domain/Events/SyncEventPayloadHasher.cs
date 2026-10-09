using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Restaurant.Sync.Bootstrap;

namespace Restaurant.Sync.Events;

/// <summary>
/// Olay gövdesinin bütünlük özeti: anahtarları sıralanmış (kanonik) JSON'un SHA-256'sı.
/// Kutu ve bulut aynı sınıfı kullanır; alan sırası özeti değiştirmez, tek bir değerin
/// değişmesi değiştirir. Zarf özete girmez.
/// </summary>
public static class SyncEventPayloadHasher
{
    public static string Compute(BootstrapRow body)
    {
        return Convert.ToHexStringLower(SHA256.HashData(ToCanonicalJson(body)));
    }

    public static byte[] ToCanonicalJson(BootstrapRow body)
    {
        using var stream = new System.IO.MemoryStream();

        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteRow(writer, body);
        }

        return stream.ToArray();
    }

    private static void WriteRow(Utf8JsonWriter writer, BootstrapRow row)
    {
        writer.WriteStartObject();

        writer.WriteStartObject("owned");
        foreach (var (name, children) in row.Owned.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            writer.WriteStartArray(name);
            foreach (var child in children)
            {
                WriteRow(writer, child);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();

        writer.WriteStartObject("values");
        foreach (var (name, value) in row.Values.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            writer.WritePropertyName(name);
            WriteCanonical(writer, value);
        }

        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    // Sayılar ve metinler ham biçimleriyle yazılır: kutu ve bulut aynı JSON metnini görür.
    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonical(writer, item);
                }

                writer.WriteEndArray();
                break;

            default:
                element.WriteTo(writer);
                break;
        }
    }
}
