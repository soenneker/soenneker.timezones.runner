using Clipper2Lib;
using System.Threading.Tasks;
using Soenneker.TimeZones.Runner.Configuration;
using System.Threading;

namespace Soenneker.TimeZones.Runner.Tests;

public sealed class TimeZonesRunnerTests
{
    [Test]
    public async ValueTask Single_polygon_normalizes_orientation_and_closes_the_outer_ring()
    {
        Path64 path = [new Point64(0, 0), new Point64(0, 100), new Point64(100, 0)];
        var polygons = Geometry.ClipperGeometry.ToMultiPolygon([path], 3);
        var ring = polygons[0][0];
        await Assert.That(ring.Count).IsEqualTo(4);
        await Assert.That(ring[0]).IsEqualTo(ring[^1]);
        await Assert.That(ring[0].Longitude).IsEqualTo(100 / Geometry.ClipperGeometry.Scale);
        await Assert.That(Geometry.ClipperGeometry.ToMultiPolygon([path], 4).Count).IsEqualTo(0);
    }

    [Test]
    public async ValueTask Single_way_requires_a_closed_ring_and_preserves_the_input_snapshot()
    {
        long[] nodes = [1, 2, 3, 1];
        var stitched = Geometry.RingStitcher.Stitch([nodes], 4);
        nodes[1] = 9;
        await Assert.That(stitched.Rings[0][1]).IsEqualTo(2L);
        await Assert.That(Geometry.RingStitcher.Stitch([[1L, 2L, 3L]], 3).IncompleteChainsDropped).IsEqualTo(1);
        await Assert.That(Geometry.RingStitcher.Stitch([nodes], 5).Rings.Count).IsEqualTo(0);
    }

    [Test]
    public async ValueTask Defaults_to_world_scope(CancellationToken cancellationToken)
    {
        RunnerOptions options = RunnerOptionsParser.Parse([]);

        await Assert.That(options.Scope).IsEqualTo("world");
        await Assert.That(options.ForceDownload).IsFalse();
        await Assert.That(options.SkipMd5Checking).IsFalse();
        await Assert.That(options.IncludeAdminBoundaries).IsTrue();
        await Assert.That(options.UsePyosmiumPrefilter).IsTrue();
        await Assert.That(options.PythonVersion).IsEqualTo("3.12");
        await Assert.That(options.AutoInstallPython).IsTrue();
        await Assert.That(options.MinRingPoints).IsEqualTo(4);
    }

    [Test]
    public async ValueTask Can_skip_md5_checking(CancellationToken cancellationToken)
    {
        RunnerOptions options = RunnerOptionsParser.Parse(["--skip-md5-checking"]);

        await Assert.That(options.SkipMd5Checking).IsTrue();
    }

    [Test]
    public async ValueTask Can_disable_pyosmium_prefilter(CancellationToken cancellationToken)
    {
        RunnerOptions options = RunnerOptionsParser.Parse(["--disable-pyosmium-prefilter"]);

        await Assert.That(options.UsePyosmiumPrefilter).IsFalse();
    }

    [Test]
    public async ValueTask Can_exclude_admin_boundaries(CancellationToken cancellationToken)
    {
        RunnerOptions options = RunnerOptionsParser.Parse(["--exclude-admin-boundaries"]);

        await Assert.That(options.IncludeAdminBoundaries).IsFalse();
    }

    [Test]
    public async ValueTask Can_disable_python_auto_install(CancellationToken cancellationToken)
    {
        RunnerOptions options = RunnerOptionsParser.Parse(["--disable-python-auto-install"]);

        await Assert.That(options.AutoInstallPython).IsFalse();
    }
}
