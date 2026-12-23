using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Clipper2Lib;
using Microsoft.Extensions.Logging;
using Soenneker.Python.Util.Abstract;
using Soenneker.Tests.HostedUnit;
using Soenneker.TimeZones.Runner.Configuration;
using Soenneker.TimeZones.Runner.GeoJson;
using Soenneker.TimeZones.Runner.Models;
using Soenneker.TimeZones.Runner.Osm;
using Soenneker.TimeZones.Runner.Validation;
using Soenneker.Utils.Directory.Abstract;
using Soenneker.Utils.File.Abstract;
using Soenneker.Utils.Path.Abstract;
using Soenneker.Utils.Process.Abstract;

namespace Soenneker.TimeZones.Runner.Tests;

[ClassDataSource<Host>(Shared = SharedType.PerTestSession)]
public sealed class TimeZonesRunnerIntegrationTests : HostedUnitTest
{
    private readonly IFileUtil _fileUtil;

    private const string _runIntegrationEnvironmentVariable = "RUN_TIMEZONE_PBF_INTEGRATION_TEST";
    private const string _antarcticaPbfUrl = "https://download.geofabrik.de/antarctica-latest.osm.pbf";

    public TimeZonesRunnerIntegrationTests(Host host) : base(host)
    {
        _fileUtil = Resolve<IFileUtil>(true);
    }

    [Test]
    public async ValueTask Writer_preserves_coordinate_precision_and_signs(CancellationToken cancellationToken)
    {
        string path = Path.GetTempFileName();
        try
        {
            var feature = new TimeZoneFeature("Test", [[[new(-179.9999999, -89.9999999), new(1.25000004, 0.00000006),
                new(-0.00000006, -0.0), new(-179.9999999, -89.9999999)]]], new BoundingBox(-90, 90, -180, 180));
            await TimeZoneGeoJsonWriter.Write(path, [feature], _fileUtil, cancellationToken);
            using var json = System.Text.Json.JsonDocument.Parse(await _fileUtil.Read(path, cancellationToken: cancellationToken));
            var ring = json.RootElement.GetProperty("features")[0].GetProperty("geometry").GetProperty("coordinates")[0][0];
            await Assert.That(ring.GetRawText()).IsEqualTo("[[-179.9999999,-89.9999999],[1.25,0.0000001],[-0.0000001,-0],[-179.9999999,-89.9999999]]");
        }
        finally
        {
            await _fileUtil.Delete(path);
        }
    }

    [Test]
    public async ValueTask Antarctica_pbf_runs_through_pyosmium_pipeline(CancellationToken cancellationToken)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(_runIntegrationEnvironmentVariable), "true", StringComparison.OrdinalIgnoreCase))
            return;

        IDirectoryUtil directoryUtil = Resolve<IDirectoryUtil>(true);
        IFileUtil fileUtil = Resolve<IFileUtil>(true);
        IPathUtil pathUtil = Resolve<IPathUtil>(true);
        IPythonUtil pythonUtil = Resolve<IPythonUtil>(true);
        IProcessUtil processUtil = Resolve<IProcessUtil>(true);
        ILoggerFactory loggerFactory = Resolve<ILoggerFactory>(true);

        string integrationDirectory = await directoryUtil.CreateTempDirectory(cancellationToken: cancellationToken);
        string toolsDirectory = Path.Combine(integrationDirectory, "tools");
        string pbfPath = Path.Combine(integrationDirectory, "antarctica-latest.osm.pbf");

        try
        {
            await Download(_antarcticaPbfUrl, pbfPath, cancellationToken: cancellationToken);

            var options = new RunnerOptions
            {
                Scope = "url",
                ExtractUrl = _antarcticaPbfUrl,
                CacheDirectory = integrationDirectory,
                AutoInstallPython = true
            };
            var extract = new ExtractDefinition
            {
                Name = "Antarctica Geofabrik PBF",
                Url = _antarcticaPbfUrl,
                CacheFileName = Path.GetFileName(pbfPath)
            };

            var prefilter = new PyosmiumPrefilter(fileUtil, directoryUtil, pythonUtil, processUtil, loggerFactory.CreateLogger<PyosmiumPrefilter>());
            string filteredPath = await prefilter.EnsureFilteredExtract(extract, pbfPath, options, toolsDirectory, force: true, cancellationToken);

            await Assert.That(await fileUtil.Exists(filteredPath, cancellationToken: cancellationToken)).IsTrue();

            var extractor = new OsmTimeZoneExtractor(fileUtil, loggerFactory.CreateLogger<OsmTimeZoneExtractor>());
            var globalPaths = new Dictionary<string, Paths64>(StringComparer.Ordinal);
            ExtractStats stats = extractor.ExtractComplete(extract, filteredPath, options, globalPaths);
            List<TimeZoneFeature> features = TimeZonesRunner.BuildFeatures(globalPaths, options.MinRingPoints);

            TimeZoneDatasetValidator.Validate(features, options.MinRingPoints);

            string outputPath = Path.Combine(integrationDirectory, "antarctica-timezones.geojson");
            await TimeZoneGeoJsonWriter.Write(outputPath, features, fileUtil, cancellationToken);

            await Assert.That(stats.TimezoneRelationsFound).IsGreaterThan(0);
            await Assert.That(stats.WaysLoaded).IsGreaterThan(0);
            await Assert.That(stats.NodesLoaded).IsGreaterThan(0);
            await Assert.That(features.Count).IsGreaterThan(0);
            await Assert.That(new FileInfo(outputPath).Length).IsGreaterThan(0);
        }
        finally
        {
            await directoryUtil.DeleteIfExists(integrationDirectory);
        }
    }

    private async ValueTask Download(string url, string destinationPath, CancellationToken cancellationToken = default)
    {
        using var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Soenneker.TimeZones.Runner.Tests");

        await using Stream responseStream = await client.GetStreamAsync(url, cancellationToken: cancellationToken);
        await using FileStream destinationStream = _fileUtil.OpenWrite(destinationPath);
        await responseStream.CopyToAsync(destinationStream, cancellationToken: cancellationToken);
    }
}
