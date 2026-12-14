namespace Soenneker.TimeZones.Runner.Geometry;

/// <summary>
/// Represents the ring stitch result record.
/// </summary>
/// <param name="Rings">The rings.</param>
/// <param name="IncompleteChainsDropped">The incomplete chains dropped.</param>
public sealed record RingStitchResult(List<long[]> Rings, int IncompleteChainsDropped);
