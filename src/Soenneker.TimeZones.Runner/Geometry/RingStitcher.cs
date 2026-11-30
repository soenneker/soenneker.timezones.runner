namespace Soenneker.TimeZones.Runner.Geometry;

/// <summary>
/// Represents the ring stitch result record.
/// </summary>
/// <param name="Rings">The rings.</param>
/// <param name="IncompleteChainsDropped">The incomplete chains dropped.</param>
public sealed record RingStitchResult(List<long[]> Rings, int IncompleteChainsDropped);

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
        var ways = new List<long[]>();
        var endpoints = new Dictionary<long, Queue<int>>();
        foreach (long[] nodes in wayNodeIds)
        {
            if (nodes.Length < 2) continue;
            int index = ways.Count;
            ways.Add((long[])nodes.Clone());
            IndexEndpoint(nodes[0], index);
            if (nodes[^1] != nodes[0])
                IndexEndpoint(nodes[^1], index);
        }

        var consumed = new bool[ways.Count];
        var rings = new List<long[]>();
        var segments = new LinkedList<(long[] Nodes, bool Reversed)>();
        int dropped = 0;
        for (int seed = 0; seed < ways.Count; seed++)
        {
            if (consumed[seed]) continue;
            consumed[seed] = true;
            long[] initial = ways[seed];
            segments.Clear();
            segments.AddLast((initial, false));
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
                    segments.AddLast((nodes, reverse));
                    last = reverse ? nodes[0] : nodes[^1];
                }
                else
                {
                    bool reverse = first != nodes[^1];
                    segments.AddFirst((nodes, reverse));
                    first = reverse ? nodes[^1] : nodes[0];
                }
                count = checked(count + nodes.Length - 1);
            } while (count <= 2 || first != last);

            if (count <= 2 || first != last || count < minRingPoints)
            {
                dropped++;
                continue;
            }

            if (segments.Count == 1)
            {
                rings.Add(initial);
                continue;
            }

            var ring = new long[count];
            int offset = 0;
            foreach ((long[] nodes, bool reversed) in segments)
            {
                int skip = offset == 0 ? 0 : 1;
                if (reversed)
                {
                    for (int i = nodes.Length - 1 - skip; i >= 0; i--)
                        ring[offset++] = nodes[i];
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

        void IndexEndpoint(long endpoint, int index)
        {
            if (!endpoints.TryGetValue(endpoint, out Queue<int>? indices))
                endpoints[endpoint] = indices = new Queue<int>();
            indices.Enqueue(index);
        }

        int FirstAvailable(long endpoint)
        {
            Queue<int> indices = endpoints[endpoint];
            while (indices.TryPeek(out int index))
            {
                if (!consumed[index]) return index;
                indices.Dequeue();
            }
            return int.MaxValue;
        }
    }
}
