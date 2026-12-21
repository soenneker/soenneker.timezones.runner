using System.Globalization;
using System.Runtime.CompilerServices;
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

        Span<byte> point = stackalloc byte[32];
        foreach (List<List<Coordinate>> polygon in multiPolygon)
        {
            writer.WriteStartArray();

            foreach (List<Coordinate> ring in polygon)
            {
                writer.WriteStartArray();

                foreach (Coordinate coordinate in ring)
                {
                    WritePoint(writer, coordinate, point);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void WritePoint(Utf8JsonWriter writer, Coordinate coordinate, Span<byte> point)
    {
        double longitude = Math.Round(coordinate.Longitude, 7, MidpointRounding.AwayFromZero);
        double latitude = Math.Round(coordinate.Latitude, 7, MidpointRounding.AwayFromZero);
        if (Math.Abs(longitude) <= 180 && Math.Abs(latitude) <= 180)
        {
            // One complete JSON value, including two signs, three integer digits and seven decimals per axis.
            point[0] = (byte)'[';
            int end = 1 + FormatCoordinate(point[1..], longitude);
            point[end++] = (byte)',';
            end += FormatCoordinate(point[end..], latitude);
            point[end++] = (byte)']';
            writer.WriteRawValue(point[..end], skipInputValidation: true);
            return;
        }

        writer.WriteStartArray();
        WriteCoordinate(writer, longitude);
        WriteCoordinate(writer, latitude);
        writer.WriteEndArray();
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int FormatCoordinate(Span<byte> buffer, double value)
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

        return end;
    }

    private static void WriteCoordinate(Utf8JsonWriter writer, double value)
    {
        Span<byte> buffer = stackalloc byte[64];
        if (Math.Abs(value) <= 180)
        {
            int end = FormatCoordinate(buffer, value);
            writer.WriteRawValue(buffer[..end], skipInputValidation: true);
        }
        else if (value.TryFormat(buffer, out int written, "0.#######", CultureInfo.InvariantCulture))
            writer.WriteRawValue(buffer[..written], skipInputValidation: true);
        else
            writer.WriteRawValue(value.ToString("0.#######", CultureInfo.InvariantCulture), skipInputValidation: true);
    }
}
