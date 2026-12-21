namespace Soenneker.TimeZones.Runner.Geometry;

/// <summary>
/// Represents the ring stitcher.
/// </summary>
public static class RingStitcher
{
    /// <summary>
    /// Stitches ring Stitcher.
    /// </summary>
    /// <param name="wayNodeIds">way Node Ids to process.</param>
    /// <param name="minRingPoints">Min Ring Points for the stitch operation.</param>
    /// <returns>The resulting ring Stitch Result.</returns>
    public static RingStitchResult Stitch(IEnumerable<long[]> wayNodeIds, int minRingPoints)
    {
        var ways = new List<long[]>(wayNodeIds.TryGetNonEnumeratedCount(out int count) ? count : 0);
        foreach (long[] nodes in wayNodeIds)
        {
            if (nodes.Length >= 2)
                ways.Add((long[])nodes.Clone());
        }

        return StitchSnapshot(ways, minRingPoints);
    }

    internal static RingStitchResult StitchSnapshot(List<long[]> ways, int minRingPoints)
    {
        if (ways.Count == 0)
            return new RingStitchResult([], 0);

        if (ways.Count == 1)
        {
            long[] nodes = ways[0];
            return nodes.Length > 2 && nodes.Length >= minRingPoints && nodes[0] == nodes[^1]
                ? new RingStitchResult(ways, 0)
                : new RingStitchResult([], 1);
        }

        // Link the two endpoints of each way into per-node chains in input order.
        var endpoints = new Dictionary<long, int>(ways.Count);
        var links = new (int First, int Last)[ways.Count];
        for (int i = ways.Count - 1; i >= 0; i--)
        {
            long[] nodes = ways[i];
            links[i].First = endpoints.GetValueOrDefault(nodes[0], int.MaxValue);
            endpoints[nodes[0]] = i;
            if (nodes[^1] != nodes[0])
            {
                links[i].Last = endpoints.GetValueOrDefault(nodes[^1], int.MaxValue);
                endpoints[nodes[^1]] = i;
            }
        }

        var consumed = new bool[ways.Count];
        var rings = new List<long[]>();
        var left = new List<(long[] Nodes, bool Reversed)>();
        var right = new List<(long[] Nodes, bool Reversed)>();
        int dropped = 0;
        for (int seed = 0; seed < ways.Count; seed++)
        {
            if (consumed[seed]) continue;
            consumed[seed] = true;
            long[] initial = ways[seed];
            left.Clear();
            right.Clear();
            right.Add((initial, false));
            long first = initial[0], last = initial[^1];
            int count = initial.Length;
            do
            {
                // Retain input order when more than one way can join either end.
                int next = Math.Min(FirstAvailable(first), FirstAvailable(last));
                if (next == int.MaxValue) break;
                consumed[next] = true;
                long[] nodes = ways[next];
                if (last == nodes[0] || last == nodes[^1])
                {
                    bool reverse = last != nodes[0];
                    right.Add((nodes, reverse));
                    last = reverse ? nodes[0] : nodes[^1];
                }
                else
                {
                    bool reverse = first != nodes[^1];
                    left.Add((nodes, reverse));
                    first = reverse ? nodes[^1] : nodes[0];
                }
                count = checked(count + nodes.Length - 1);
            } while (count <= 2 || first != last);

            if (count <= 2 || first != last || count < minRingPoints)
            {
                dropped++;
                continue;
            }

            if (left.Count == 0 && right.Count == 1)
            {
                rings.Add(initial);
                continue;
            }

            var ring = new long[count];
            int offset = 0;
            for (int i = -left.Count; i < right.Count; i++)
            {
                (long[] nodes, bool reversed) = i < 0 ? left[-i - 1] : right[i];
                int skip = offset == 0 ? 0 : 1;
                if (reversed)
                {
                    for (int j = nodes.Length - 1 - skip; j >= 0; j--)
                        ring[offset++] = nodes[j];
                }
                else
                {
                    nodes.AsSpan(skip).CopyTo(ring.AsSpan(offset));
                    offset += nodes.Length - skip;
                }
            }
            rings.Add(ring);
        }

        return new RingStitchResult(rings, dropped);

        int FirstAvailable(long endpoint)
        {
            int first = endpoints[endpoint];
            int index = first;
            while (index != int.MaxValue && consumed[index])
                index = ways[index][0] == endpoint ? links[index].First : links[index].Last;

            if (index != first)
                endpoints[endpoint] = index;

            return index;
        }
    }
}
