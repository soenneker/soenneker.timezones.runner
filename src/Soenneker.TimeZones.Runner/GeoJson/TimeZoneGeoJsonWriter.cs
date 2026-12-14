using System.Globalization;
using System.Text.Json;
using Soenneker.TimeZones.Runner.Models;
using Soenneker.Utils.File.Abstract;

namespace Soenneker.TimeZones.Runner.GeoJson;

/// <summary>
/// Represents the time zone geo json writer.
/// </summary>
public static class TimeZoneGeoJsonWriter
{
    /// <summary>
    /// Writes time Zone Geo JSON Writer.
    /// </summary>
    /// <param name="outputPath">Path of the output to use.</param>
    /// <param name="features">features to process.</param>
    /// <param name="fileUtil">File Util for the write operation.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A task that completes when the write operation is complete.</returns>
    public static async Task Write(string outputPath, IReadOnlyList<TimeZoneFeature> features, IFileUtil fileUtil, CancellationToken cancellationToken)
    {
        string fullOutputPath = Path.GetFullPath(outputPath);
        await fileUtil.WriteAtomically(fullOutputPath, async (stream, ct) =>
        {
            await using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false });

            writer.WriteStartObject();
            writer.WriteString("type", "FeatureCollection");
            writer.WritePropertyName("features");
            writer.WriteStartArray();

            foreach (TimeZoneFeature feature in features)
            {
                ct.ThrowIfCancellationRequested();
                WriteFeature(writer, feature);
                if (writer.BytesPending >= 64 * 1024)
                    await writer.FlushAsync(ct);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();

            await writer.FlushAsync(ct);
        }, log: false, cancellationToken);
    }

    private static void WriteFeature(Utf8JsonWriter writer, TimeZoneFeature feature)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "Feature");

        writer.WritePropertyName("properties");
        writer.WriteStartObject();
        writer.WriteString("tzid", feature.Tzid);
        writer.WriteNumber("minLat", feature.BoundingBox.MinLat);
        writer.WriteNumber("maxLat", feature.BoundingBox.MaxLat);
        writer.WriteNumber("minLon", feature.BoundingBox.MinLon);
        writer.WriteNumber("maxLon", feature.BoundingBox.MaxLon);
        writer.WriteEndObject();

        writer.WritePropertyName("geometry");
        writer.WriteStartObject();
        writer.WriteString("type", "MultiPolygon");
        writer.WritePropertyName("coordinates");
        WriteCoordinates(writer, feature.MultiPolygon);
        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    private static void WriteCoordinates(Utf8JsonWriter writer, List<List<List<Coordinate>>> multiPolygon)
    {
        writer.WriteStartArray();

        foreach (List<List<Coordinate>> polygon in multiPolygon)
        {
            writer.WriteStartArray();

            foreach (List<Coordinate> ring in polygon)
            {
                writer.WriteStartArray();

                foreach (Coordinate coordinate in ring)
                {
                    writer.WriteStartArray();
                    WriteCoordinate(writer, coordinate.Longitude);
                    WriteCoordinate(writer, coordinate.Latitude);
                    writer.WriteEndArray();
                }

                writer.WriteEndArray();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }

    private static void WriteCoordinate(Utf8JsonWriter writer, double value)
    {
        value = Math.Round(value, 7, MidpointRounding.AwayFromZero);
        Span<byte> buffer = stackalloc byte[64];
        if (Math.Abs(value) <= 180)
        {
            // Seven fractional digits fit in a scaled UInt32 over the full coordinate range.
            uint scaled = (uint)Math.Round(Math.Abs(value) * 10_000_000);
            int start = double.IsNegative(value) ? 1 : 0;
            buffer[0] = (byte)'-';
            (scaled / 10_000_000).TryFormat(buffer[start..], out int digits, provider: CultureInfo.InvariantCulture);
            int end = start + digits;
            uint fraction = scaled % 10_000_000;
            if (fraction != 0)
            {
                buffer[end++] = (byte)'.';
                fraction.TryFormat(buffer[end..], out int fractionalDigits, "D7", CultureInfo.InvariantCulture);
                end += fractionalDigits;
                while (buffer[end - 1] == (byte)'0')
                    end--;
            }

            writer.WriteRawValue(buffer[..end], skipInputValidation: true);
        }
        else if (value.TryFormat(buffer, out int written, "0.#######", CultureInfo.InvariantCulture))
            writer.WriteRawValue(buffer[..written], skipInputValidation: true);
        else
            writer.WriteRawValue(value.ToString("0.#######", CultureInfo.InvariantCulture), skipInputValidation: true);
    }
}
