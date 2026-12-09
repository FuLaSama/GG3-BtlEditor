using System.Numerics;
using BtlCore.Front;

namespace LayerMap.Core;

public static class RiverNetwork
{
    // Each bit denotes a hex edge, clockwise from north. Variant is the sprite's
    // position in the original def_mapterrain.xml list (not the XML idx attribute).
    static readonly int[][] Sprites = [
        [1,1,2,2,4,4,8,8,16,16,32,32],
        [9,9,9,18,18,18,36,36,36,10,10,10,20,20,20,40,40,40,17,17,17,34,34,34,5,5,5,3,3,6,6,12,12,24,24,48,48,33,33],
        [21,21,42,42,19,11,38,22,13,44,26,25,52,50,41,37]
    ];
    static readonly Dictionary<int, (int Type, int Variant)> ByEdges = Sprites
        .SelectMany((variants, g) => variants.Select((mask, v) => (mask, Type: 46 + g, Variant: v)))
        .GroupBy(x => x.mask).ToDictionary(g => g.Key, g => (g.First().Type, g.First().Variant));

    public static int Edges(int type, int variant) =>
        type is >= 46 and <= 48 && (uint)variant < Sprites[type - 46].Length ? Sprites[type - 46][variant] : 0;

    internal static (int Type, int Variant) Sprite(int mask) => ByEdges[mask];

    internal static double[] Measure(IReadOnlyList<int> samples, int width, double sx, double sy,
        int cx, int cy)
    {
        // Project the observed river pixels towards each edge. Two adjacent cells
        // may both contain a meander without sharing a river at their common edge.
        double[] reach = [-40, -40, -40, -40, -40, -40];
        ReadOnlySpan<double> dx = [0, .866, .866, 0, -.866, -.866];
        ReadOnlySpan<double> dy = [-1, -.5, .5, 1, .5, -.5];
        foreach (int i in samples)
        {
            double x = (i % width + .5) / sx - cx, y = (i / width + .5) / sy - cy;
            for (int d = 0; d < 6; d++) reach[d] = Math.Max(reach[d], x * dx[d] + y * dy[d]);
        }
        return reach;
    }

    internal static int[] Connect(int cols, int rows, IReadOnlyList<double[]?> reaches, Func<int, bool> isWater)
    {
        int total = reaches.Count;
        var masks = new int[total];
        var parent = Enumerable.Range(0, total).ToArray();
        var links = new List<(int Cell, int Other, int Direction, double Score)>();
        for (int i = 0; i < total; i++)
        {
            if (reaches[i] is not { } reach) continue;
            for (int d = 0; d < 6; d++)
            {
                int j = BattleHexGrid.NeighborIndex(cols, rows, i, d);
                if (j <= i || reaches[j] is not { } other) continue;
                double a = reach[d], b = other[(d + 3) % 6];
                links.Add((i, j, d, Math.Min(a, b) * 2 + a + b));
            }
        }
        int Root(int i)
        {
            while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
            return i;
        }
        // Grow a forest in order of crossing evidence. This suppresses triangle
        // loops caused by wider raster lines, while guaranteeing reciprocal edges.
        foreach (var (i, j, d, _) in links.OrderByDescending(link => link.Score))
        {
            int next = masks[i] | (1 << d), back = masks[j] | (1 << ((d + 3) % 6));
            if (!ByEdges.ContainsKey(next) || !ByEdges.ContainsKey(back)) continue;
            int a = Root(i), b = Root(j);
            if (a == b) continue;
            masks[i] = next; masks[j] = back; parent[b] = a;
        }
        for (int i = 0; i < total; i++)
        {
            if (reaches[i] is not { } reach || BitOperations.PopCount((uint)masks[i]) > 1) continue;
            int coast = -1, lonely = -1;
            for (int d = 0; d < 6; d++)
            {
                int j = BattleHexGrid.NeighborIndex(cols, rows, i, d);
                if (j >= 0 && isWater(j) && (coast < 0 || reach[d] > reach[coast])) coast = d;
                if ((j < 0 || reaches[j] == null) && (lonely < 0 || reach[d] > reach[lonely])) lonely = d;
            }
            if (coast >= 0) masks[i] |= 1 << coast;
            if (masks[i] == 0) masks[i] = 1 << Math.Max(0, lonely);
        }
        return masks;
    }
}
